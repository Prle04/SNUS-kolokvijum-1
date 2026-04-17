using SNUS_Luka_Prlincevic_SV36_2023.models;
using SNUS_Luka_Prlincevic_SV36_2023.services;
using SNUS_Luka_Prlincevic_SV36_2023.utils;

try
{
    var (config, jobs) = XmlConfigLoader.Load("config.xml");

    var system = new ProcessingSystem(config);

    var logger = new JobLogger("joblog.txt");
    logger.Subscribe(system);


    //Kada se neki posao uspesno izvrsi ispisujemo rezultat
    system.JobCompleted += (job, result) =>
    {
        Console.WriteLine($"COMPLETED: {job.Type} -> {result}");
    };

    //Isto i za neuspesno izvrsavanje
    system.JobFailed += (job, msg) =>
    {
        Console.WriteLine($"FAILED: {job.Type} -> {msg}");
    };

    //Ucitavam sve poslove
    foreach (var job in jobs)
    {
        system.Submit(job);
    }

    //Pokrecem tek ovde sistem!
    system.Start();

    var producerCts = new CancellationTokenSource();
    var producerTasks = new List<Task>();

    int producerCount = config.WorkerCount;


    //Simuliram da dolaze poslovi!
    for (int p = 0; p < producerCount; p++)
    {
        int producerId = p + 1;

        producerTasks.Add(Task.Run(async () =>
        {
            var random = new Random(Guid.NewGuid().GetHashCode());

            while (!producerCts.Token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(random.Next(500, 2000), producerCts.Token);

                    Job newJob;

                    if (random.Next(2) == 0)
                    {
                        int delay = random.Next(500, 5000);
                        newJob = new Job
                        {
                            Id = Guid.NewGuid(),
                            Type = JobType.IO,
                            Payload = $"delay:{delay}",
                            Priority = random.Next(1, 4)
                        };
                    }
                    else
                    {
                        int number = random.Next(5000, 20000);
                        int threads = random.Next(1, 5);

                        newJob = new Job
                        {
                            Id = Guid.NewGuid(),
                            Type = JobType.Prime,
                            Payload = $"numbers:{number},threads:{threads}",
                            Priority = random.Next(1, 4)
                        };
                    }

                    system.Submit(newJob);
                    Console.WriteLine($"[PRODUCER {producerId}] Added {newJob.Type} job");
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Producer {producerId} error: {ex.Message}");
                }
            }
        }));
    }
    Console.WriteLine("pritisni ENTER za izlaz");
    Console.ReadLine();

    producerCts.Cancel();
    await Task.WhenAll(producerTasks);

    await system.StopAsync();

    Console.WriteLine("Sistem zaustavljen.");
}
catch (Exception ex)
{
    Console.WriteLine($"Fatal error: {ex.Message}");
}