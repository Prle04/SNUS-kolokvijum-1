using System.Collections.Concurrent;
using SNUS_Luka_Prlincevic_SV36_2023.models;

namespace SNUS_Luka_Prlincevic_SV36_2023.services
{
    //Ako dodje do faila pre samog izvrsavanja onda radi ova klasa
    // Ako nije poslednji pokusaj onda uhvati upise history, pocne ponovo, a ako je poslednji onda kraj abort i upise history
    public class JobPreExecutionHandler
    {
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource<int>> _jobResults;
        private readonly PriorityQueue<Job, int> _jobQueue;
        private readonly object _queueLock;
        private readonly SemaphoreSlim _queueSignal;
        private readonly List<JobExecutionInfo> _executionHistory;
        private readonly object _historyLock;

        public JobPreExecutionHandler(
            ConcurrentDictionary<Guid, TaskCompletionSource<int>> jobResults,
            PriorityQueue<Job, int> jobQueue,
            object queueLock,
            SemaphoreSlim queueSignal,
            List<JobExecutionInfo> executionHistory,
            object historyLock)
        {
            _jobResults = jobResults;
            _jobQueue = jobQueue;
            _queueLock = queueLock;
            _queueSignal = queueSignal;
            _executionHistory = executionHistory;
            _historyLock = historyLock;
        }

        public void Handle(Job job, string reason, Action<Job, string>? jobFailed)
        {
            bool isLastAttempt = job.RetryCount >= 3;

            if (!isLastAttempt)
            {
                jobFailed?.Invoke(job, $"{reason} Pokušaj {job.RetryCount}/3 neuspešan. Job vraćen u red.");

                AddToHistory(CreatePreExecutionFailureInfo(job, reason, false));
                RequeueJob(job);
            }
            else
            {
                jobFailed?.Invoke(job, $"ABORT: {reason} Pokušaj {job.RetryCount}/3.");

                if (_jobResults.TryGetValue(job.Id, out var tcs))
                {
                    tcs.TrySetException(new TimeoutException(reason));
                }

                AddToHistory(CreatePreExecutionFailureInfo(job, reason, true));
            }
        }

        private void RequeueJob(Job job)
        {
            job.AttemptStartedAt = DateTime.UtcNow;

            lock (_queueLock)
            {
                _jobQueue.Enqueue(job, job.Priority);
            }

            _queueSignal.Release();
        }

        private void AddToHistory(JobExecutionInfo info)
        {
            lock (_historyLock)
            {
                _executionHistory.Add(info);
            }
        }

        private JobExecutionInfo CreatePreExecutionFailureInfo(Job job, string reason, bool aborted)
        {
            return new JobExecutionInfo
            {
                JobId = job.Id,
                Type = job.Type,
                Success = false,
                Aborted = aborted,
                Result = null,
                Duration = DateTime.UtcNow - job.AttemptStartedAt,
                FinishedAt = DateTime.UtcNow,
                Message = aborted
                    ? $"ABORT on attempt {job.RetryCount}/3 before execution: {reason}"
                    : $"Attempt {job.RetryCount}/3 failed before execution: {reason}"
            };
        }
    }
}