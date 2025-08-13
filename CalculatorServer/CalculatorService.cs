using System;
using System.Threading.Tasks;
using Grpc.Core;
using Shared;
using Google.Protobuf.Collections;
using Microsoft.Extensions.Logging;
using System.Linq;

namespace CalculatorServer.Services
{
    public class CalculatorService : Calculator.CalculatorBase
    {
        private readonly VectorClock _vectorClock;
        private readonly Random _random = new Random();
        private readonly ILogger<CalculatorService> _logger;

        public CalculatorService(VectorClock vectorClock, ILogger<CalculatorService> logger)
        {
            _vectorClock = vectorClock;
            _logger = logger;
        }

        private bool SimulateError()
        {
            // 25% chance of failure (1 in 4)
            return _random.Next(4) == 0; 
        }

        public override async Task<CalculationResponse> Square(CalculationRequest request, ServerCallContext context)
        {
            return await ProcessOperation(request, 
                number => number * number, 
                "square");
        }

        public override async Task<CalculationResponse> Cube(CalculationRequest request, ServerCallContext context)
        {
            return await ProcessOperation(request,
                number => number * number * number,
                "cube");
        }

        private async Task<CalculationResponse> ProcessOperation(
            CalculationRequest request,
            Func<int, int> operation,
            string operationName)
        {
            try
            {
                // 1. Convert MapField to Dictionary and merge incoming clock
                var incomingClock = request.VectorClock?.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
                _vectorClock.Merge(incomingClock);
                
                // 2. Increment server's clock
                _vectorClock.Increment();

                // 3. Simulate processing delay (2-5 seconds)
                int delay = _random.Next(2000, 5000);
                await Task.Delay(delay);

                // Get clock snapshot before potential rollback
                var clockSnapshot = _vectorClock.GetClockSnapshot();

                // 4. Random failure simulation
                if (SimulateError())
                {
                    _vectorClock.SimulateErrorAndRollback("Random failure simulation");
                    return new CalculationResponse
                    {
                        IsSuccess = false,
                        Message = $"Server failed to process {operationName} operation (random failure)",
                        VectorClock = { clockSnapshot }
                    };
                }

                // 5. Validate input
                if (request.Number < 0)
                {
                    _vectorClock.SimulateErrorAndRollback("Negative number input");
                    return new CalculationResponse
                    {
                        IsSuccess = false,
                        Message = $"Cannot process {operationName} of negative numbers",
                        VectorClock = { clockSnapshot }
                    };
                }

                // Successful operation
                return new CalculationResponse
                {
                    Result = operation(request.Number),
                    IsSuccess = true,
                    Message = $"{operationName} operation successful",
                    VectorClock = { _vectorClock.GetClockSnapshot() }
                };
            }
            catch (Exception ex)
            {
                _vectorClock.SimulateErrorAndRollback($"Unexpected error: {ex.Message}");
                _logger.LogError(ex, "Operation failed");
                throw;
            }
        }
    }
}