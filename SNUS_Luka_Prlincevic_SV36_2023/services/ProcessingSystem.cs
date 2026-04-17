using System.Collections.Concurrent;
using System.Threading;
using SNUS_Luka_Prlincevic_SV36_2023.models;
using SNUS_Luka_Prlincevic_SV36_2023.utils;
namespace SNUS_Luka_Prlincevic_SV36_2023.services;

public class ProcessingSystem
{

    

    //Konfiguracija ucitana iz xmla
    private readonly SystemConfig _config;
    private readonly string _reportsFolderPath = "reports";
   
    //Core servisi
    private readonly JobExecutor _jobExecutor = new();
    private readonly JobAttemptService _jobAttemptService;
    private readonly JobResultHandler _jobResultHandler;
    private readonly JobPreExecutionHandler _jobPreExecutionHandler;
    private readonly JobSubmissionService _jobSubmissionService;

    // Glavne kolekcije i stanje sistema

    //Svi poslovi koji se trebaju izvrsiti
    private readonly PriorityQueue<Job, int> _jobQueue = new();

    //Ovo je mapa svih jobova tako da imam job id i job naravno konkurentna
    private readonly ConcurrentDictionary<Guid, Job> _allJobs = new();

    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<int>> _jobResults = new();

    //Sluzi za idempodentnost
    private readonly ConcurrentDictionary<Guid, byte> _processedOrQueued = new();

    //Lista svih zavrsenih pokusaja, koristi se za izvestaje
    private readonly List<JobExecutionInfo> _executionHistory = new();


    // Synchronization / thread-safety

    //Locker da bih mogao da odrzim konkurentnost odnosno, priority queue nije thread safe
    private readonly object _queueLock = new();
    private readonly object _historyLock = new();
    private readonly object _processedLock = new();
    private readonly object _workersLock = new();
    //Signalizira da u redu ima poslova
    private readonly SemaphoreSlim _queueSignal = new(0);


    // Worker lifecycle
    private int _availableWorkers;
    //Da mogu da zaustavim petlje
    private readonly CancellationTokenSource _cts = new();
    //Cuva taskove worker petlji i eventualno report petlje
    private readonly List<Task> _backgroundTasks = new();


    //Eventi za usepsan i neuspesan posao
    public event Action<Job, int>? JobCompleted;
    public event Action<Job, string>? JobFailed;

    public ProcessingSystem(SystemConfig config)
    {
        _config = config;
        _availableWorkers = config.WorkerCount;
        _jobAttemptService = new JobAttemptService(_jobExecutor);
        _jobResultHandler = new JobResultHandler(_jobResults, _jobQueue, _queueLock, _queueSignal);
        _jobPreExecutionHandler = new JobPreExecutionHandler(_jobResults, _jobQueue, _queueLock, 
                    _queueSignal, _executionHistory, _historyLock);
        _jobSubmissionService = new JobSubmissionService(_config, _jobQueue, _queueLock, _allJobs,
            _jobResults, _processedOrQueued, _processedLock, _queueSignal);

    }

    //Public API
    public JobHandle Submit(Job job)
    {
        return _jobSubmissionService.Submit(job);
    }
    public Job? GetJob(Guid id)
    {
        _allJobs.TryGetValue(id, out var job);
        return job?.Clone();
    }
    public IEnumerable<Job> GetTopJobs(int n)
    {
        if (n <= 0)
            return Enumerable.Empty<Job>();

        lock (_queueLock)
        {
            return _jobQueue.UnorderedItems
                .OrderBy(x => x.Priority)
                .ThenBy(x => x.Element.SubmittedAt)
                .Take(n)
                .Select(x => x.Element)
                .ToList();
        }
    }
    public void Start()
    {
        _backgroundTasks.Add(Task.Run(() => WorkerLoopAsync(_cts.Token)));
        _backgroundTasks.Add(Task.Run(() => ReportLoopAsync(_cts.Token)));
        _backgroundTasks.Add(Task.Run(() => QueueTimeoutLoopAsync(_cts.Token)));

    }
    public async Task StopAsync()
    {
        _cts.Cancel();

        _queueSignal.Release();

        await Task.WhenAll(_backgroundTasks);
    }
    public List<JobExecutionInfo> GetExecutionHistorySnapshot()
    {
        lock (_historyLock)
        {
            return _executionHistory.ToList();
        }
    }

    //Background petlje

    //Uzima job iz reda i prosledjuje ga na obradu ako ima resursa
    private async Task WorkerLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                //Cekaj dok ne dobijes signal da ima neki job
                await _queueSignal.WaitAsync(cancellationToken);

                Job? job = null;

                //Ako ima job uzmi ga
                lock (_queueLock)
                {
                    if (_jobQueue.Count > 0)
                    {
                        job = _jobQueue.Dequeue();
                    }
                }

                //Ako nema nastavi da cekas
                if (job == null)
                    continue;



                //Koliko nam radnika treba
                int requiredWorkers = GetRequiredWorkers(job);

                bool reserved = false;
                lock (_workersLock)
                {
                    if (_availableWorkers >= requiredWorkers)
                    {
                        _availableWorkers -= requiredWorkers;
                        reserved = true;
                    }
                }

                if (!reserved)
                {

                    lock (_queueLock)
                    {
                        _jobQueue.Enqueue(job, job.Priority);
                    }

                    _queueSignal.Release();
                    await Task.Delay(50, cancellationToken);
                    continue;
                }

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await ExecuteJobWithRetriesAsync(job);
                    }
                    finally
                    {
                        lock (_workersLock)
                        {
                            _availableWorkers += requiredWorkers;
                        }

                        _queueSignal.Release();
                    }
                }, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Greška u worker petlji: {ex.Message}");
            }
        }
    }
   
    //Kontrola da job ne ostane predugo u redu
    private async Task QueueTimeoutLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                List<Job> expiredJobs = new();

                lock (_queueLock)
                {
                    int count = _jobQueue.Count;

                    for (int i = 0; i < count; i++)
                    {
                        var job = _jobQueue.Dequeue();

                        var attemptElapsed = DateTime.UtcNow - job.AttemptStartedAt;

                        if (attemptElapsed >= TimeSpan.FromSeconds(2))
                        {
                            expiredJobs.Add(job);
                        }
                        else
                        {
                            _jobQueue.Enqueue(job, job.Priority);
                        }
                    }
                }

                foreach (var job in expiredJobs)
                {
                    job.RetryCount++;
                    _jobPreExecutionHandler.Handle(job, "Job je prekoračio dozvoljeno vreme od 2 sekunde za ovaj pokušaj.", JobFailed);
                }

                await Task.Delay(50, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Greška u queue-timeout petlji: {ex.Message}");
            }
        }
    }
   
    //Periodicno generisanje izvestaja
    private async Task ReportLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken);
                var snapshot = GetExecutionHistorySnapshot();
                ReportGenerator.GenerateReport(snapshot, _reportsFolderPath);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Greška u report petlji: {ex.Message}");
            }
        }
    }

    //Core processing tj. upravljam jednim attempt ciklusom
    private async Task ExecuteJobWithRetriesAsync(Job job)
    {
        int attempt = job.RetryCount + 1;

        var attemptResult = await _jobAttemptService.RunAttemptAsync(job, attempt);
      
        AddToHistory(attemptResult.ExecutionInfo);

        if (attemptResult.Success)
        {
            _jobResultHandler.HandleSuccess(job, attemptResult, JobCompleted);
            return;
        }

        _jobResultHandler.HandleFailure(job, attemptResult, attempt, JobFailed);
        return;
    }

    //Helpers za queue/history
    private void AddToHistory(JobExecutionInfo info)
    {
        lock (_historyLock)
        {
            _executionHistory.Add(info);
        }
    }
    private int GetRequiredWorkers(Job job)
    {
        if (job.Type == JobType.IO)
            return 1;

        if (job.Type == JobType.Prime)
        {
            int requested = _jobExecutor.ParsePrimeThreadCount(job.Payload);
            return requested;
        }

        return 1;
    }

}