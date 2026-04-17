using System.Collections.Concurrent;
using SNUS_Luka_Prlincevic_SV36_2023.models;

namespace SNUS_Luka_Prlincevic_SV36_2023.services
{
    //Prijem novog posla u sistem
    //Proverava idempodentnost, da li je red pun...
    public class JobSubmissionService
    {
        private readonly SystemConfig _config;
        private readonly PriorityQueue<Job, int> _jobQueue;
        private readonly object _queueLock;
        private readonly ConcurrentDictionary<Guid, Job> _allJobs;
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource<int>> _jobResults;
        private readonly ConcurrentDictionary<Guid, byte> _processedOrQueued;
        private readonly object _processedLock;
        private readonly SemaphoreSlim _queueSignal;

        public JobSubmissionService(
            SystemConfig config,
            PriorityQueue<Job, int> jobQueue,
            object queueLock,
            ConcurrentDictionary<Guid, Job> allJobs,
            ConcurrentDictionary<Guid, TaskCompletionSource<int>> jobResults,
            ConcurrentDictionary<Guid, byte> processedOrQueued,
            object processedLock,
            SemaphoreSlim queueSignal)
        {
            _config = config;
            _jobQueue = jobQueue;
            _queueLock = queueLock;
            _allJobs = allJobs;
            _jobResults = jobResults;
            _processedOrQueued = processedOrQueued;
            _processedLock = processedLock;
            _queueSignal = queueSignal;
        }

        public JobHandle Submit(Job job)
        {
            if (job == null)
                throw new ArgumentNullException(nameof(job));

            //Proveravam idempodentnost
            lock (_processedLock)
            {
                if (!_processedOrQueued.TryAdd(job.Id, 0))
                    throw new InvalidOperationException($"Job sa ID {job.Id} već postoji u sistemu.");
            }

            var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

            lock (_queueLock)
            {
                if (_jobQueue.Count >= _config.MaxQueueSize)
                {
                    _processedOrQueued.TryRemove(job.Id, out _);
                    throw new InvalidOperationException("Red poslova je pun.");
                }

                job.SubmittedAt = DateTime.UtcNow;
                job.AttemptStartedAt = DateTime.UtcNow;
                job.RetryCount = 0;

                _allJobs[job.Id] = job;
                _jobResults[job.Id] = tcs;
                _jobQueue.Enqueue(job, job.Priority);
            }

            _queueSignal.Release();

            return new JobHandle
            {
                Id = job.Id,
                Result = tcs.Task
            };
        }
    }
}   