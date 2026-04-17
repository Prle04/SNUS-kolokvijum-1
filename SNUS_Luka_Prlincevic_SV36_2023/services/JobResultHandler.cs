using System.Collections.Concurrent;
using SNUS_Luka_Prlincevic_SV36_2023.models;

namespace SNUS_Luka_Prlincevic_SV36_2023.services
{

    //Obradjujem ishod
    //Ako je uspeo pokusaj zavrsi rezultat i emituj event
    //Ako je pao onda uradi retry ili exception ako je finalno
    public class JobResultHandler
    {
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource<int>> _jobResults;
        private readonly PriorityQueue<Job, int> _jobQueue;
        private readonly object _queueLock;
        private readonly SemaphoreSlim _queueSignal;

        public JobResultHandler(
            ConcurrentDictionary<Guid, TaskCompletionSource<int>> jobResults,
            PriorityQueue<Job, int> jobQueue,
            object queueLock,
            SemaphoreSlim queueSignal)
        {
            _jobResults = jobResults;
            _jobQueue = jobQueue;
            _queueLock = queueLock;
            _queueSignal = queueSignal;
        }

        public void HandleSuccess(Job job, JobAttemptResult attemptResult, Action<Job, int>? jobCompleted)
        {
            if (_jobResults.TryGetValue(job.Id, out var tcs))
            {
                tcs.TrySetResult(attemptResult.Result!.Value);
            }

            jobCompleted?.Invoke(job, attemptResult.Result!.Value);
        }

        public void HandleFailure(Job job, JobAttemptResult attemptResult, int attempt, Action<Job, string>? jobFailed)
        {
            jobFailed?.Invoke(job,
                attemptResult.IsLastAttempt
                    ? $"ABORT: {attemptResult.Exception!.Message} Pokušaj {attempt}/3."
                    : $"Pokušaj {attempt}/3 neuspešan tokom izvršavanja: {attemptResult.Exception!.Message}");

            if (attemptResult.IsLastAttempt)
            {
                if (_jobResults.TryGetValue(job.Id, out var tcs))
                {
                    tcs.TrySetException(new Exception(
                        $"Job {job.Id} aborted after 3 failed attempts.",
                        attemptResult.Exception));
                }
            }
            else
            {
                job.RetryCount++;
                RequeueJob(job);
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
    }
}