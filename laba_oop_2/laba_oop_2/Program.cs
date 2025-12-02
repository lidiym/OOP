using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OopMonitoringLab
{
    // ==========================
    // 1. МОДЕЛЬ ЗАПРОСА И ОТВЕТА
    // ==========================
    public class Request
    {
        public string ServiceName { get; set; } = string.Empty;
        public int PayloadSize { get; set; }
        public int? DeadlineMs { get; set; }

        public Request(string serviceName, int payloadSize, int? deadlineMs = null)
        {
            ServiceName = serviceName;
            PayloadSize = payloadSize;
            DeadlineMs = deadlineMs;
        }
    }

    public class Response
    {
        public bool IsSuccess { get; set; }
        public int LatencyMs { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public int AttemptsCount { get; set; } = 1; 
        public bool WasRetried { get; set; } = false; 

        public Response(bool isSuccess, int latencyMs, string? errorCode = null,
                       string? errorMessage = null, int attemptsCount = 1, bool wasRetried = false)
        {
            IsSuccess = isSuccess;
            LatencyMs = latencyMs;
            ErrorCode = errorCode;
            ErrorMessage = errorMessage;
            AttemptsCount = attemptsCount;
            WasRetried = wasRetried;
        }
    }

    // ======================
    // 2. ИНТЕРФЕЙС ПОЛИТИКИ ПОВТОРОВ
    // ======================
    public interface IRetryPolicy
    {
        int MaxRetryCount { get; }
        int RetryDelayMs { get; }

        bool ShouldRetry(Response response, int currentRetryCount);
        void WaitBeforeRetry(int retryNumber);
    }

    public class FixedRetryPolicy : IRetryPolicy
    {
        public int MaxRetryCount { get; }
        public int RetryDelayMs { get; }

        public FixedRetryPolicy(int maxRetryCount, int retryDelayMs)
        {
            if (maxRetryCount < 0)
                throw new ArgumentException("Количество повторов не может быть отрицательным", nameof(maxRetryCount));
            if (retryDelayMs < 0)
                throw new ArgumentException("Задержка повтора не может быть отрицательной", nameof(retryDelayMs));

            MaxRetryCount = maxRetryCount;
            RetryDelayMs = retryDelayMs;
        }

        public bool ShouldRetry(Response response, int currentRetryCount)
        {
            return !response.IsSuccess && currentRetryCount < MaxRetryCount;
        }

        public void WaitBeforeRetry(int retryNumber)
        {
            if (RetryDelayMs > 0)
            {
                Console.WriteLine($"  ↳ Повтор #{retryNumber}: ожидание {RetryDelayMs} мс...");
                Thread.Sleep(RetryDelayMs);
            }
        }
    }

    // ======================
    // 3. ИНТЕРФЕЙС СЕРВИСА
    // ======================
    public interface IService
    {
        string Name { get; }
        int BaseLatencyMs { get; }
        double FailureProbability { get; }
        IRetryPolicy? RetryPolicy { get; set; }
        Response Process(Request request);
    }

    // =======================
    // 4. БАЗОВЫЙ КЛАСС СЕРВИСА
    // =======================
    public abstract class ServiceBase : IService
    {
        public string Name { get; protected set; }
        public int BaseLatencyMs { get; protected set; }
        public double FailureProbability { get; protected set; }
        public IRetryPolicy? RetryPolicy { get; set; }

        private static readonly Random _random = new Random();
        private int _savedByRetryCount = 0; 

        public int SavedByRetryCount => _savedByRetryCount;

        protected ServiceBase(string name, int baseLatencyMs, double failureProbability)
        {
            Name = name;
            BaseLatencyMs = baseLatencyMs;

            if (failureProbability < 0 || failureProbability > 1)
                throw new ArgumentException("Вероятность отказа должна быть от 0 до 1", nameof(failureProbability));

            FailureProbability = failureProbability;
        }

        protected virtual int GenerateLatency(int payloadSize)
        {
            int payloadFactor = payloadSize / 1024;
            int randomVariation = _random.Next(-10, 11);

            return Math.Max(0, BaseLatencyMs + payloadFactor + randomVariation);
        }

        protected virtual bool IsRequestSuccessful()
        {
            return _random.NextDouble() > FailureProbability;
        }

        public virtual Response Process(Request request)
        {
            Response? finalResponse = null;
            int totalAttempts = 0;
            int totalLatency = 0;
            bool wasRetried = false;

            try
            {
                for (int attempt = 0; attempt <= (RetryPolicy?.MaxRetryCount ?? 0); attempt++)
                {
                    totalAttempts++;

                    var attemptResponse = ProcessSingleAttempt(request);
                    totalLatency += attemptResponse.LatencyMs;

                    finalResponse = attemptResponse;

                    if (RetryPolicy == null ||
                        !RetryPolicy.ShouldRetry(attemptResponse, attempt) ||
                        attempt == RetryPolicy.MaxRetryCount)
                    {
                        break;
                    }

                    if (attemptResponse.IsSuccess)
                    {
                        break;
                    }


                    wasRetried = true;
                    RetryPolicy.WaitBeforeRetry(attempt + 1);

                    LogRetryAttempt(request, attempt + 1, attemptResponse);
                }

                var response = new Response(
                    isSuccess: finalResponse?.IsSuccess ?? false,
                    latencyMs: totalLatency,
                    errorCode: finalResponse?.ErrorCode,
                    errorMessage: finalResponse?.ErrorMessage,
                    attemptsCount: totalAttempts,
                    wasRetried: wasRetried
                );

                if (wasRetried && response.IsSuccess)
                {
                    Interlocked.Increment(ref _savedByRetryCount);
                    LogSavedByRetry(request, response);
                }

                Log(request, response);

                return response;
            }
            catch (Exception ex)
            {
                return new Response(false, totalLatency, "PROCESSING_ERROR",
                                  $"Ошибка при обработке: {ex.Message}", totalAttempts, wasRetried);
            }
        }

        private Response ProcessSingleAttempt(Request request)
        {
            int latency = GenerateLatency(request.PayloadSize);

            if (latency > 0)
            {
                Thread.Sleep(Math.Min(latency, 10)); 
            }

            bool isSuccess = IsRequestSuccessful();

            if (isSuccess)
            {
                return new Response(true, latency);
            }
            else
            {
                string[] errorCodes = { "SERVICE_UNAVAILABLE", "TIMEOUT", "INTERNAL_ERROR", "VALIDATION_ERROR" };
                string[] errorMessages =
                {
                    "Сервис временно недоступен",
                    "Превышено время ожидания",
                    "Внутренняя ошибка сервиса",
                    "Ошибка валидации запроса"
                };

                int errorIndex = _random.Next(errorCodes.Length);
                return new Response(false, latency, errorCodes[errorIndex], errorMessages[errorIndex]);
            }
        }


        protected virtual void Log(Request request, Response response)
        {
            Console.ForegroundColor = response.IsSuccess ? ConsoleColor.Green : ConsoleColor.Red;

            string retryInfo = response.AttemptsCount > 1 ? $" (попыток: {response.AttemptsCount})" : "";
            string savedInfo = response.WasRetried && response.IsSuccess ? " [СОХРАНЕН ПОВТОРОМ]" : "";

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Сервис '{Name}': " +
                            $"Запрос ({request.PayloadSize} байт) " +
                            $"-> {response.LatencyMs} мс{retryInfo}, " +
                            $"Статус: {(response.IsSuccess ? "УСПЕХ" : "ОШИБКА")}{savedInfo}");
            Console.ResetColor();

            if (!response.IsSuccess && response.ErrorMessage != null)
            {
                Console.WriteLine($"       Код ошибки: {response.ErrorCode}, Сообщение: {response.ErrorMessage}");
            }
        }


        protected virtual void LogRetryAttempt(Request request, int retryNumber, Response failedResponse)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"       ⮡ Попытка повтора #{retryNumber} после ошибки: {failedResponse.ErrorCode}");
            Console.ResetColor();
        }

 
        protected virtual void LogSavedByRetry(Request request, Response response)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"       ★ Запрос спасен благодаря повторной попытке!");
            Console.ResetColor();
        }
    }

    // ==============================
    // 5. КОНКРЕТНЫЕ СЕРВИСЫ
    // ==============================
    public class FastService : ServiceBase
    {
        public FastService()
            : base("FastService", baseLatencyMs: 50, failureProbability: 0.05)
        {
            RetryPolicy = new FixedRetryPolicy(maxRetryCount: 2, retryDelayMs: 50);
        }

        protected override int GenerateLatency(int payloadSize)
        {
            int payloadFactor = payloadSize / 2048;
            int randomVariation = new Random().Next(-5, 6);

            return Math.Max(0, BaseLatencyMs + payloadFactor + randomVariation);
        }
    }

    public class SlowService : ServiceBase
    {
        public SlowService()
            : base("SlowService", baseLatencyMs: 200, failureProbability: 0.15)
        {
            RetryPolicy = new FixedRetryPolicy(maxRetryCount: 1, retryDelayMs: 100);
        }

        protected override int GenerateLatency(int payloadSize)
        {
            int payloadFactor = payloadSize / 512;
            int randomVariation = new Random().Next(-20, 21);

            return Math.Max(0, BaseLatencyMs + payloadFactor + randomVariation);
        }
    }

    public class ReliableService : ServiceBase
    {
        public ReliableService()
            : base("ReliableService", baseLatencyMs: 100, failureProbability: 0.01)
        {
            RetryPolicy = new FixedRetryPolicy(maxRetryCount: 3, retryDelayMs: 30);
        }

        public override Response Process(Request request)
        {
            if (request.DeadlineMs.HasValue && request.DeadlineMs < BaseLatencyMs)
            {
                return new Response(false, 0, "DEADLINE_EXCEEDED",
                    $"Запрос отклонен: дедлайн {request.DeadlineMs} мс меньше базовой задержки {BaseLatencyMs} мс");
            }

            return base.Process(request);
        }
    }

    public class AdaptiveService : ServiceBase
    {
        public AdaptiveService()
            : base("AdaptiveService", baseLatencyMs: 150, failureProbability: 0.10)
        {
            RetryPolicy = new FixedRetryPolicy(maxRetryCount: 4, retryDelayMs: 75);
        }

        protected override bool IsRequestSuccessful()
        {
  
            double randomValue = new Random().NextDouble();
            if (randomValue < 0.2) 
            {
                return randomValue > 0.15; 
            }

            return base.IsRequestSuccessful();
        }
    }

    // ==============================
    // 6. МЕТРИКИ И СБОР НАБЛЮДАЕМОСТИ
    // ==============================
    public class ServiceMetrics
    {
        public string ServiceName { get; }
        public int TotalRequests { get; private set; }
        public int SuccessfulRequests { get; private set; }
        public int FailedRequests { get; private set; }
        public int TotalAttempts { get; private set; } 
        public int SavedByRetryCount { get; private set; } 
        public double AverageLatencyMs { get; private set; }
        public int MaxLatencyMs { get; private set; }
        public double TotalLatency { get; private set; }

        public ServiceMetrics(string serviceName)
        {
            ServiceName = serviceName;
            TotalRequests = 0;
            SuccessfulRequests = 0;
            FailedRequests = 0;
            TotalAttempts = 0;
            SavedByRetryCount = 0;
            AverageLatencyMs = 0;
            MaxLatencyMs = 0;
            TotalLatency = 0;
        }

        public double ErrorRate =>
            TotalRequests == 0 ? 0.0 : (double)FailedRequests / TotalRequests;

        public double AverageAttemptsPerRequest =>
            TotalRequests == 0 ? 0.0 : (double)TotalAttempts / TotalRequests;

        public double SavedByRetryRate =>
            TotalRequests == 0 ? 0.0 : (double)SavedByRetryCount / TotalRequests;

        public void Update(Response response, int savedByRetryCount = 0)
        {
            TotalRequests++;
            TotalAttempts += response.AttemptsCount;
            SavedByRetryCount = savedByRetryCount;

            if (response.IsSuccess)
            {
                SuccessfulRequests++;
            }
            else
            {
                FailedRequests++;
            }

            if (response.LatencyMs > MaxLatencyMs)
            {
                MaxLatencyMs = response.LatencyMs;
            }

            TotalLatency += response.LatencyMs;
            AverageLatencyMs = TotalRequests > 0 ? TotalLatency / TotalRequests : 0;
        }

        public void DisplayMetrics(ServiceHealth healthStatus)
        {
            Console.WriteLine($"\n=== МЕТРИКИ СЕРВИСА '{ServiceName}' ===");
            Console.WriteLine($"Статус здоровья: {GetHealthStatusString(healthStatus)}");
            Console.WriteLine($"Всего запросов: {TotalRequests}");
            Console.WriteLine($"Всего попыток: {TotalAttempts}");
            Console.WriteLine($"Среднее попыток на запрос: {AverageAttemptsPerRequest:F2}");
            Console.WriteLine($"Успешных: {SuccessfulRequests}");
            Console.WriteLine($"Ошибочных: {FailedRequests}");
            Console.WriteLine($"Спасено повторами: {SavedByRetryCount}");
            Console.WriteLine($"Процент ошибок: {ErrorRate:P2}");
            Console.WriteLine($"Процент спасенных: {SavedByRetryRate:P2}");
            Console.WriteLine($"Средняя задержка: {AverageLatencyMs:F2} мс");
            Console.WriteLine($"Максимальная задержка: {MaxLatencyMs} мс");
            Console.WriteLine("================================\n");
        }

        private string GetHealthStatusString(ServiceHealth health)
        {
            return health switch
            {
                ServiceHealth.Healthy => "Здоров ✓",
                ServiceHealth.Degraded => "Деградировал ⚠",
                ServiceHealth.Unhealthy => "Нездоров ✗",
                _ => "Неизвестно"
            };
        }
    }

    public interface IMetricsCollector
    {
        void RegisterService(IService service);
        void Record(Request request, Response response);
        IReadOnlyCollection<ServiceMetrics> GetCurrentMetrics();
    }

    public class InMemoryMetricsCollector : IMetricsCollector
    {
        private readonly Dictionary<string, ServiceMetrics> _metricsByService = new Dictionary<string, ServiceMetrics>();
        private readonly Dictionary<string, ServiceBase> _services = new Dictionary<string, ServiceBase>();

        public void RegisterService(IService service)
        {
            if (!_metricsByService.ContainsKey(service.Name))
            {
                _metricsByService[service.Name] = new ServiceMetrics(service.Name);

                if (service is ServiceBase serviceBase)
                {
                    _services[service.Name] = serviceBase;
                }
            }
        }

        public void Record(Request request, Response response)
        {
            try
            {
                if (_metricsByService.TryGetValue(request.ServiceName, out var metrics))
                {
                    int savedCount = 0;
                    if (_services.TryGetValue(request.ServiceName, out var service))
                    {
                        savedCount = service.SavedByRetryCount;
                    }

                    metrics.Update(response, savedCount);
                }
                else
                {
                    _metricsByService[request.ServiceName] = new ServiceMetrics(request.ServiceName);
                    _metricsByService[request.ServiceName].Update(response);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка при записи метрик: {ex.Message}");
            }
        }

        public IReadOnlyCollection<ServiceMetrics> GetCurrentMetrics()
        {
            return _metricsByService.Values;
        }
    }

    // ============================
    // 7. ОЦЕНКА "ЗДОРОВЬЯ" СЕРВИСА
    // ============================
    public enum ServiceHealth
    {
        Healthy,
        Degraded,
        Unhealthy
    }

    public class ServiceHealthEvaluator
    {
        public double MaxHealthyErrorRate { get; set; } = 0.05;
        public double MaxDegradedErrorRate { get; set; } = 0.20;
        public int MaxHealthyLatencyMs { get; set; } = 150;
        public int MaxDegradedLatencyMs { get; set; } = 400;
        public double MaxHealthyAvgAttempts { get; set; } = 1.2; 

        public ServiceHealth Evaluate(ServiceMetrics metrics)
        {
            if (metrics.TotalRequests == 0)
                return ServiceHealth.Healthy;

            double errorRate = metrics.ErrorRate;
            double avgLatency = metrics.AverageLatencyMs;
            double avgAttempts = metrics.AverageAttemptsPerRequest;


            bool excessiveRetries = avgAttempts > MaxHealthyAvgAttempts;

            if (errorRate <= MaxHealthyErrorRate && avgLatency <= MaxHealthyLatencyMs && !excessiveRetries)
            {
                return ServiceHealth.Healthy;
            }
            else if (errorRate <= MaxDegradedErrorRate && avgLatency <= MaxDegradedLatencyMs)
            {
                return ServiceHealth.Degraded;
            }
            else
            {
                return ServiceHealth.Unhealthy;
            }
        }
    }

    // ======================
    // 8. ГЛАВНЫЙ МОДУЛЬ (Main)
    // ======================
    public class Program
    {
        public static void Main(string[] args)
        {
            Console.WriteLine("===== МОДЕЛИРОВАНИЕ РАСПРЕДЕЛЕННОЙ СИСТЕМЫ С ПОВТОРНЫМИ ПОПЫТКАМИ =====");

            try
            {
                IService fastService = new FastService();
                IService slowService = new SlowService();
                IService reliableService = new ReliableService();
                IService adaptiveService = new AdaptiveService();

                IMetricsCollector metricsCollector = new InMemoryMetricsCollector();
                metricsCollector.RegisterService(fastService);
                metricsCollector.RegisterService(slowService);
                metricsCollector.RegisterService(reliableService);
                metricsCollector.RegisterService(adaptiveService);

                ServiceHealthEvaluator healthEvaluator = new ServiceHealthEvaluator();

                List<IService> allServices = new List<IService>
                {
                    fastService,
                    slowService,
                    reliableService,
                    adaptiveService
                };

                Console.WriteLine("\n=== ПОЛИТИКИ ПОВТОРНЫХ ПОПЫТОК ===");
                foreach (var service in allServices)
                {
                    var retryPolicy = service.RetryPolicy;
                    if (retryPolicy != null)
                    {
                        Console.WriteLine($"{service.Name}: Макс. повторов = {retryPolicy.MaxRetryCount}, " +
                                        $"Задержка = {retryPolicy.RetryDelayMs} мс");
                    }
                    else
                    {
                        Console.WriteLine($"{service.Name}: Без политики повторов");
                    }
                }
                Console.WriteLine("==================================\n");

                List<Request> requests = GenerateRequests(100, allServices);

                Console.WriteLine($"Сгенерировано {requests.Count} запросов\n");

                int requestsProcessed = 0;
                foreach (var request in requests)
                {
                    try
                    {
                        IService? service = allServices.FirstOrDefault(s => s.Name == request.ServiceName);

                        if (service == null)
                        {
                            Console.WriteLine($"ОШИБКА: Сервис '{request.ServiceName}' не найден!");
                            continue;
                        }

                        Response response = service.Process(request);
                        metricsCollector.Record(request, response);

                        requestsProcessed++;

                        if (requestsProcessed % 15 == 0)
                        {
                            DisplayCurrentMetrics(metricsCollector, healthEvaluator);
                            Console.WriteLine($"Обработано запросов: {requestsProcessed}/{requests.Count}\n");
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"ОШИБКА при обработке запроса: {ex.Message}");
                    }
                }

                Console.WriteLine("\n" + new string('=', 60));
                Console.WriteLine("ФИНАЛЬНЫЕ МЕТРИКИ СИСТЕМЫ С ПОВТОРНЫМИ ПОПЫТКАМИ");
                Console.WriteLine(new string('=', 60));

                DisplayCurrentMetrics(metricsCollector, healthEvaluator);

                var allMetrics = metricsCollector.GetCurrentMetrics();
                int totalRequests = allMetrics.Sum(m => m.TotalRequests);
                int totalAttempts = allMetrics.Sum(m => m.TotalAttempts);
                int totalSuccessful = allMetrics.Sum(m => m.SuccessfulRequests);
                int totalFailed = allMetrics.Sum(m => m.FailedRequests);
                int totalSaved = allMetrics.Sum(m => m.SavedByRetryCount);

                Console.WriteLine("\n=== РАСШИРЕННАЯ СТАТИСТИКА СИСТЕМЫ ===");
                Console.WriteLine($"Всего обработано запросов: {totalRequests}");
                Console.WriteLine($"Всего выполнено попыток: {totalAttempts}");
                Console.WriteLine($"Среднее попыток на запрос: {(double)totalAttempts / totalRequests:F2}");
                Console.WriteLine($"Успешных запросов: {totalSuccessful}");
                Console.WriteLine($"Ошибочных запросов: {totalFailed}");
                Console.WriteLine($"Спасено повторами: {totalSaved}");
                Console.WriteLine($"Общий процент ошибок: {(double)totalFailed / totalRequests:P2}");
                Console.WriteLine($"Эффективность повторов: {(double)totalSaved / Math.Max(1, totalFailed + totalSaved):P2}");
                Console.WriteLine("======================================\n");

                Console.WriteLine("\n=== АНАЛИЗ ЭФФЕКТИВНОСТИ ПОЛИТИК ПОВТОРОВ ===");
                foreach (var metric in allMetrics)
                {
                    var service = allServices.First(s => s.Name == metric.ServiceName);
                    var policy = service.RetryPolicy;

                    if (policy != null)
                    {
                        double efficiency = metric.SavedByRetryCount > 0 ?
                            (double)metric.SavedByRetryCount / (metric.SavedByRetryCount + metric.FailedRequests) : 0;

                        Console.WriteLine($"{metric.ServiceName}:");
                        Console.WriteLine($"  Повторов: до {policy.MaxRetryCount}, задержка {policy.RetryDelayMs} мс");
                        Console.WriteLine($"  Спасено запросов: {metric.SavedByRetryCount} из {metric.TotalRequests}");
                        Console.WriteLine($"  Эффективность: {efficiency:P2}");
                        Console.WriteLine($"  Среднее попыток: {metric.AverageAttemptsPerRequest:F2}");
                        Console.WriteLine();
                    }
                }

                Console.WriteLine("Моделирование завершено!");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Критическая ошибка в приложении: {ex.Message}");
                Console.WriteLine($"StackTrace: {ex.StackTrace}");
            }

            Console.WriteLine("\nНажмите любую клавишу для выхода...");
            Console.ReadKey();
        }

        private static List<Request> GenerateRequests(int count, List<IService> services)
        {
            var requests = new List<Request>();
            var random = new Random();
            var serviceNames = services.Select(s => s.Name).ToArray();

            for (int i = 0; i < count; i++)
            {
                string serviceName;

                if (random.Next(100) < 60)
                {
                    serviceName = serviceNames[random.Next(serviceNames.Length)];
                }
                else
                {
                    string[] preferredServices = { "ReliableService", "FastService" };
                    serviceName = preferredServices[random.Next(preferredServices.Length)];
                }

                int payloadSize = random.Next(100, 5001);
                int? deadline = random.Next(0, 100) < 30 ? random.Next(50, 500) : (int?)null;

                requests.Add(new Request(serviceName, payloadSize, deadline));
            }

            return requests;
        }

        private static void DisplayCurrentMetrics(IMetricsCollector collector, ServiceHealthEvaluator evaluator)
        {
            Console.WriteLine("\n" + new string('-', 50));
            Console.WriteLine("ТЕКУЩИЕ МЕТРИКИ СЕРВИСОВ (С ПОВТОРНЫМИ ПОПЫТКАМИ)");
            Console.WriteLine(new string('-', 50));

            var metrics = collector.GetCurrentMetrics();
            foreach (var metric in metrics.OrderBy(m => m.ServiceName))
            {
                ServiceHealth health = evaluator.Evaluate(metric);
                metric.DisplayMetrics(health);
            }
        }
    }
}