using CalculatorServer;
using Google.Protobuf.Collections;
using Grpc.Core;
using Grpc.Net.Client;
using Shared;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CalculatorClient
{
    class Program
    {
        private static VectorClock _clientClock = null!;
        private static string _clientId = null!;
        private static readonly Dictionary<string, GrpcChannel> _serverChannels = new();
        private static readonly Random _random = new();

        static async Task Main(string[] args)
        {
            try
            {
                _clientId = $"client-{Guid.NewGuid().ToString()[..8]}";
                _clientClock = new VectorClock(_clientId, LogMessage);
                
                Console.WriteLine($"Client ID: {_clientId}");
                Console.WriteLine("Initializing server connections...");
                
                InitializeServers();

                // Test server connections
                if (!await TestServerConnections())
                {
                    Console.WriteLine("⚠️ Could not connect to servers. Please ensure servers are running.");
                    return;
                }

                await RunClientLoop();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Fatal error: {ex.Message}");
            }
        }

        private static void InitializeServers()
        {
            var httpHandler = new SocketsHttpHandler
            {
                PooledConnectionIdleTimeout = Timeout.InfiniteTimeSpan,
                ConnectTimeout = TimeSpan.FromSeconds(15),
                EnableMultipleHttp2Connections = true
            };

            _serverChannels["Server1 (Port 5001)"] = GrpcChannel.ForAddress(
                "http://localhost:5001",
                new GrpcChannelOptions { HttpHandler = httpHandler });

            _serverChannels["Server2 (Port 5002)"] = GrpcChannel.ForAddress(
                "http://localhost:5002", 
                new GrpcChannelOptions { HttpHandler = httpHandler });
        }

        private static async Task<bool> TestServerConnections()
        {
            foreach (var server in _serverChannels)
            {
                try
                {
                    var client = new Calculator.CalculatorClient(server.Value);
                    await client.SquareAsync(
                        new CalculationRequest { Number = 0 }, 
                        deadline: DateTime.UtcNow.AddSeconds(5));
                    Console.WriteLine($"✅ Connected to {server.Key}");
                }
                catch (RpcException ex) when (ex.StatusCode == StatusCode.Unavailable)
                {
                    Console.WriteLine($"❌ Connection failed for {server.Key}: {ex.Status.Detail}");
                    return false;
                }
            }
            return true;
        }

        private static async Task RunClientLoop()
        {
            while (true)
            {
                try
                {
                    Console.WriteLine("\n=== Calculator Client ===");
                    Console.WriteLine("1. Perform Calculation");
                    Console.WriteLine("2. Test Parallel Operations");
                    Console.WriteLine("3. Exit");
                    Console.Write("Select option: ");
                    
                    var option = Console.ReadLine();
                    
                    switch (option)
                    {
                        case "1":
                            await ProcessCalculation();
                            break;
                        case "2":
                            await TestParallelOperations();
                            break;
                        case "3":
                            return;
                        default:
                            Console.WriteLine("Invalid option");
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Operation failed: {ex.Message}");
                }
            }
        }

        private static async Task ProcessCalculation()
        {
            // Select server
            var selectedServer = SelectServer();
            var client = new Calculator.CalculatorClient(_serverChannels[selectedServer]);

            // Select operation
            var operationChoice = SelectOperation();

            // Increment client clock before operation
            _clientClock.Increment();
            Console.WriteLine($"\nClient clock updated: {_clientClock}");

            CalculationResponse response = operationChoice switch
            {
                "1" => await ExecuteWithRetry(() => PerformSquareOperation(client)),
                "2" => await ExecuteWithRetry(() => PerformCubeOperation(client)),
                "3" => await ExecuteWithRetry(() => PerformSlowMultiplyOperation(client)),
                _ => throw new ArgumentException("Invalid operation")
            };

            // Merge server's clock with client's
            _clientClock.Merge(response.VectorClock.ToDictionary());
            
            Console.WriteLine("\n=== Operation Result ===");
            Console.WriteLine($"Status: {(response.IsSuccess ? "SUCCESS" : "FAILED")}");
            Console.WriteLine($"Result: {response.Result}");
            Console.WriteLine($"Message: {response.Message}");
            Console.WriteLine($"Merged Vector Clock: {_clientClock}");
        }

        private static async Task<CalculationResponse> ExecuteWithRetry(
            Func<Task<CalculationResponse>> operation, 
            int maxRetries = 3)
        {
            int retryCount = 0;
            while (retryCount < maxRetries)
            {
                try
                {
                    var clockBefore = _clientClock.GetClockSnapshot();
                    var response = await operation();
                    
                    if (!response.IsSuccess)
                    {
                        _clientClock.Rollback();
                        Console.WriteLine($"Operation failed, retrying... (Attempt {retryCount + 1})");
                        retryCount++;
                        await Task.Delay(1000 * retryCount);
                        continue;
                    }
                    
                    return response;
                }
                catch (RpcException ex)
                {
                    Console.WriteLine($"RPC error: {ex.Status.Detail}");
                    retryCount++;
                    await Task.Delay(1000 * retryCount);
                }
            }
            throw new Exception($"Operation failed after {maxRetries} retries");
        }

        private static string SelectServer()
        {
            Console.WriteLine("\nAvailable servers:");
            int serverIndex = 1;
            foreach (var server in _serverChannels.Keys)
            {
                Console.WriteLine($"{serverIndex}. {server}");
                serverIndex++;
            }
            Console.Write("Select server: ");
            return Console.ReadLine() switch
            {
                "1" => "Server1 (Port 5001)",
                "2" => "Server2 (Port 5002)",
                _ => throw new ArgumentException("Invalid server selection")
            };
        }

        private static string SelectOperation()
        {
            Console.WriteLine("\nAvailable operations:");
            Console.WriteLine("1. Square");
            Console.WriteLine("2. Cube");
            Console.WriteLine("3. Slow Multiply");
            Console.Write("Select operation: ");
            return Console.ReadLine() ?? throw new ArgumentException("No operation selected");
        }

        private static async Task<CalculationResponse> PerformSquareOperation(Calculator.CalculatorClient client)
        {
            Console.Write("Enter number to square: ");
            var number = int.Parse(Console.ReadLine() ?? "0");
            
            var request = new CalculationRequest { Number = number };
            request.VectorClock.Add(_clientClock.GetClockSnapshot());

            Console.WriteLine($"Sending request to server with clock: {_clientClock}");
            return await client.SquareAsync(request);
        }

        private static async Task<CalculationResponse> PerformCubeOperation(Calculator.CalculatorClient client)
        {
            Console.Write("Enter number to cube: ");
            var number = int.Parse(Console.ReadLine() ?? "0");
            
            var request = new CalculationRequest { Number = number };
            request.VectorClock.Add(_clientClock.GetClockSnapshot());

            Console.WriteLine($"Sending request to server with clock: {_clientClock}");
            return await client.CubeAsync(request);
        }

        private static async Task<CalculationResponse> PerformSlowMultiplyOperation(Calculator.CalculatorClient client)
        {
            Console.Write("Enter first number: ");
            var a = int.Parse(Console.ReadLine() ?? "0");
            Console.Write("Enter second number: ");
            var b = int.Parse(Console.ReadLine() ?? "0");
            
            var request = new MultiplyRequest { A = a, B = b };
            request.VectorClock.Add(_clientClock.GetClockSnapshot());

            Console.WriteLine($"Sending request to server with clock: {_clientClock}");
            return await client.SlowMultiplyAsync(request);
        }

        private static async Task TestParallelOperations()
        {
            Console.WriteLine("\n=== Testing Parallel Operations ===");
            Console.WriteLine("This will send 3 parallel requests to Server 1");
            
            var originalClock = _clientClock.GetClockSnapshot();
            var tasks = new List<Task>();
            
            for (int i = 0; i < 3; i++)
            {
                tasks.Add(Task.Run(async () =>
                {
                    var client = new Calculator.CalculatorClient(_serverChannels["Server1 (Port 5001)"]);
                    var request = new CalculationRequest { Number = _random.Next(1, 10) };
                    request.VectorClock.Add(_clientClock.GetClockSnapshot());
                    
                    var response = await client.SquareAsync(request);
                    
                    lock (_clientClock)
                    {
                        _clientClock.Merge(response.VectorClock.ToDictionary());
                        Console.WriteLine($"\nParallel operation completed:");
                        Console.WriteLine($"- Number: {request.Number}");
                        Console.WriteLine($"- Result: {response.Result}");
                        Console.WriteLine($"- Current Clock: {_clientClock}");
                    }
                }));
            }
            
            await Task.WhenAll(tasks);
            
            Console.WriteLine("\n=== Final Clock State ===");
            Console.WriteLine(_clientClock);
            
            // Reset to original clock if needed
            _clientClock = new VectorClock(_clientId);
            _clientClock.Merge(originalClock);
        }

        private static void LogMessage(string message)
        {
            Console.WriteLine($"[CLOCK] {DateTime.Now:HH:mm:ss.fff} - {message}");
        }
    }
}