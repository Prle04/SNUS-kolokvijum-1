using SNUS_Luka_Prlincevic_SV36_2023.models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SNUS_Luka_Prlincevic_SV36_2023.services
{
    public class JobExecutor
    {
        private readonly Random _random = new();
        private readonly object _randomLock = new();

        private async Task<int> ExecuteSingleJobAsync(Job job, CancellationToken cancellationToken)
        {
            return job.Type switch
            {
                JobType.IO => await ExecuteIoJobAsync(job.Payload, cancellationToken),
                JobType.Prime => await ExecutePrimeJobAsync(job.Payload, cancellationToken),
                _ => throw new InvalidOperationException("Nepoznat tip posla.")
            };
        }

        private async Task<int> ExecuteIoJobAsync(string payload, CancellationToken cancellationToken)
        {
            int delay = ParseIoDelay(payload);

            await Task.Delay(delay, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            lock (_randomLock)
            {
                return _random.Next(0, 101);
            }
        }

        private int ParseIoDelay(string payload)
        {
            string cleaned = payload.Replace("_", "");
            string[] parts = cleaned.Split(',');

            foreach (var part in parts)
            {
                var trimmed = part.Trim();

                if (trimmed.StartsWith("delay:", StringComparison.OrdinalIgnoreCase))
                {
                    string value = trimmed.Substring("delay:".Length);

                    if (int.TryParse(value, out int delay))
                    {
                        return Math.Max(0, delay);
                    }
                }
            }

            throw new FormatException("Neispravan IO payload format.");
        }

        private async Task<int> ExecutePrimeJobAsync(string payload, CancellationToken cancellationToken)
        {
            int numberLimit = ParsePrimeNumberLimit(payload);
            int threadCount = ParsePrimeThreadCount(payload);

            return await Task.Run(() =>
            {
                int total = 0;

                Parallel.For(
                    2,
                    numberLimit + 1,
                    new ParallelOptions
                    {
                        MaxDegreeOfParallelism = threadCount,
                        CancellationToken = cancellationToken
                    },
                    () => 0,
                    (i, state, localCount) =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (IsPrime(i))
                            localCount++;

                        return localCount;
                    },
                    (localCount) =>
                    {
                        Interlocked.Add(ref total, localCount);
                    }
                );

                return total;
            }, cancellationToken);
        }
        private int ParsePrimeNumberLimit(string payload)
        {
            var parts = payload.Split(',');

            foreach (var part in parts)
            {
                var trimmed = part.Trim();

                if (trimmed.StartsWith("numbers:", StringComparison.OrdinalIgnoreCase))
                {
                    string valuePart = trimmed.Substring("numbers:".Length).Replace("_", "");

                    if (int.TryParse(valuePart, out int numberLimit))
                    {
                        return Math.Max(1, numberLimit);
                    }
                }
            }

            throw new FormatException("Neispravan Prime payload format.");
        }

        private bool IsPrime(int number)
        {
            if (number < 2)
                return false;

            if (number == 2)
                return true;

            if (number % 2 == 0)
                return false;

            int limit = (int)Math.Sqrt(number);

            for (int i = 3; i <= limit; i += 2)
            {
                if (number % i == 0)
                    return false;
            }

            return true;
        }

        public int ParsePrimeThreadCount(string payload)
        {
            var parts = payload.Split(',');

            foreach (var part in parts)
            {
                var trimmed = part.Trim();

                if (trimmed.StartsWith("threads:", StringComparison.OrdinalIgnoreCase))
                {
                    string valuePart = trimmed.Substring("threads:".Length).Replace("_", "");

                    if (int.TryParse(valuePart, out int threads))
                    {
                        return Math.Clamp(threads, 1, 8);
                    }
                }
            }

            return 1;
        }

        //Merimo preostalo vreme za pokusaj, ako je proslo vreme kenseluje se
        private async Task<int> ExecuteWithTimeoutAsync(Job job)
        {
            var elapsed = DateTime.UtcNow - job.AttemptStartedAt;
            var remaining = TimeSpan.FromSeconds(2) - elapsed;

            if (remaining <= TimeSpan.Zero)
                throw new TimeoutException($"Job {job.Id} je prekoračio ukupno dozvoljeno vreme od 2 sekunde.");

            using var cts = new CancellationTokenSource();

            var executionTask = ExecuteSingleJobAsync(job, cts.Token);
            var timeoutTask = Task.Delay(remaining);

            var completedTask = await Task.WhenAny(executionTask, timeoutTask);

            if (completedTask == timeoutTask)
            {
                cts.Cancel();

                try
                {
                    await executionTask;
                }
                catch (OperationCanceledException)
                {
                    // očekivano, posao je prekinut
                }

                throw new TimeoutException($"Job {job.Id} je prekoračio ukupno dozvoljeno vreme od 2 sekunde.");
            }

            return await executionTask;
        }

        public async Task<int> ExecuteAsync(Job job)
        {
            return await ExecuteWithTimeoutAsync(job);
        }
    }
}
