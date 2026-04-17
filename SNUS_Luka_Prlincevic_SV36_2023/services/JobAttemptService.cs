using SNUS_Luka_Prlincevic_SV36_2023.models;

namespace SNUS_Luka_Prlincevic_SV36_2023.services
{

    //Upravljam jednim pokusajem izvrsavanja, tj. merim trajanje, hvatam uspeh/neuspeh i pravim JobAttemptResult
    public class JobAttemptService
    {
        private readonly JobExecutor _jobExecutor;

        public JobAttemptService(JobExecutor jobExecutor)
        {
            _jobExecutor = jobExecutor;
        }

        public async Task<JobAttemptResult> RunAttemptAsync(Job job, int attempt)
        {
            DateTime attemptStart = DateTime.UtcNow;

            try
            {
                int result = await _jobExecutor.ExecuteAsync(job);
                var duration = DateTime.UtcNow - attemptStart;

                return new JobAttemptResult
                {
                    Success = true,
                    IsLastAttempt = false,
                    Result = result,
                    Exception = null,
                    ExecutionInfo = new JobExecutionInfo
                    {
                        JobId = job.Id,
                        Type = job.Type,
                        Success = true,
                        Aborted = false,
                        Result = result,
                        Duration = duration,
                        FinishedAt = DateTime.UtcNow,
                        Message = $"Success on attempt {attempt}"
                    }
                };
            }
            catch (Exception ex)
            {
                var duration = DateTime.UtcNow - attemptStart;
                bool isLastAttempt = attempt >= 3;

                return new JobAttemptResult
                {
                    Success = false,
                    IsLastAttempt = isLastAttempt,
                    Result = null,
                    Exception = ex,
                    ExecutionInfo = new JobExecutionInfo
                    {
                        JobId = job.Id,
                        Type = job.Type,
                        Success = false,
                        Aborted = isLastAttempt,
                        Result = null,
                        Duration = duration,
                        FinishedAt = DateTime.UtcNow,
                        Message = isLastAttempt
                            ? $"ABORT on attempt {attempt}/3: {ex.Message}"
                            : $"Attempt {attempt}/3 failed during execution: {ex.Message}"
                    }
                };
            }
        }
    }
}