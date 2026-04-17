using System.Xml.Linq;
using SNUS_Luka_Prlincevic_SV36_2023.models;

namespace SNUS_Luka_Prlincevic_SV36_2023.utils
{
    public static class XmlConfigLoader
    {
        public static (SystemConfig Config, List<Job> Jobs) Load(string path)
        {
            var doc = XDocument.Load(path);
            var root = doc.Element("SystemConfig")
                ?? throw new FormatException("Nedostaje SystemConfig korenski element.");

            int workerCount = int.Parse(root.Element("WorkerCount")?.Value
                ?? throw new FormatException("Nedostaje WorkerCount."));

            int maxQueueSize = int.Parse(root.Element("MaxQueueSize")?.Value
                ?? throw new FormatException("Nedostaje MaxQueueSize."));

            var config = new SystemConfig
            {
                WorkerCount = workerCount,
                MaxQueueSize = maxQueueSize
            };

            var jobs = new List<Job>();

            var jobsElement = root.Element("Jobs");
            if (jobsElement != null)
            {
                foreach (var jobElement in jobsElement.Elements("Job"))
                {
                    string typeText = jobElement.Attribute("Type")?.Value
                        ?? throw new FormatException("Job nema Type atribut.");

                    string payload = jobElement.Attribute("Payload")?.Value
                        ?? throw new FormatException("Job nema Payload atribut.");

                    string priorityText = jobElement.Attribute("Priority")?.Value
                        ?? throw new FormatException("Job nema Priority atribut.");

                    if (!Enum.TryParse<JobType>(typeText, true, out var type))
                        throw new FormatException($"Nepoznat JobType: {typeText}");

                    if (!int.TryParse(priorityText, out int priority))
                        throw new FormatException($"Neispravan Priority: {priorityText}");

                    jobs.Add(new Job
                    {
                        Id = Guid.NewGuid(),
                        Type = type,
                        Payload = payload,
                        Priority = priority
                    });
                }
            }

            return (config, jobs);
        }
    }
}