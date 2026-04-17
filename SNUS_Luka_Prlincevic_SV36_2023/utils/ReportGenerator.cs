using System.Xml.Linq;
using SNUS_Luka_Prlincevic_SV36_2023.models;

namespace SNUS_Luka_Prlincevic_SV36_2023.utils
{
    public static class ReportGenerator
    {
        public static void GenerateReport(IEnumerable<JobExecutionInfo> history, string folderPath)
        {
            Directory.CreateDirectory(folderPath);

            var snapshot = history.ToList();

            var successByType = snapshot
                .Where(x => x.Success)
                .GroupBy(x => x.Type)
                .Select(g => new
                {
                    Type = g.Key,
                    Count = g.Count()
                })
                .OrderBy(x => x.Type)
                .ToList();

            var avgDurationByType = snapshot
                .Where(x => x.Success)
                .GroupBy(x => x.Type)
                .Select(g => new
                {
                    Type = g.Key,
                    AverageMilliseconds = g.Average(x => x.Duration.TotalMilliseconds)
                })
                .OrderBy(x => x.Type)
                .ToList();

            var failedByType = snapshot
                .Where(x => !x.Success)
                .GroupBy(x => x.Type)
                .Select(g => new
                {
                    Type = g.Key,
                    Count = g.Count()
                })
                .OrderBy(x => x.Type)
                .ToList();

            var doc = new XDocument(
                new XElement("Report",
                    new XElement("GeneratedAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),

                    new XElement("ExecutedJobsByType",
                        successByType.Select(x =>
                            new XElement("JobType",
                                new XAttribute("Type", x.Type),
                                new XAttribute("Count", x.Count)))
                    ),

                    new XElement("AverageExecutionTimeByType",
                        avgDurationByType.Select(x =>
                            new XElement("JobType",
                                new XAttribute("Type", x.Type),
                                new XAttribute("AverageMilliseconds", x.AverageMilliseconds)))
                    ),

                    new XElement("FailedJobsByType",
                        failedByType.Select(x =>
                            new XElement("JobType",
                                new XAttribute("Type", x.Type),
                                new XAttribute("Count", x.Count)))
                    )
                )
            );

            RotateReports(folderPath);

            string fileName = $"report_{DateTime.Now:yyyyMMdd_HHmmss}.xml";
            string fullPath = Path.Combine(folderPath, fileName);
            doc.Save(fullPath);
        }

        private static void RotateReports(string folderPath)
        {
            var files = new DirectoryInfo(folderPath)
                .GetFiles("report_*.xml")
                .OrderBy(f => f.CreationTimeUtc)
                .ToList();

            while (files.Count >= 10)
            {
                files[0].Delete();
                files.RemoveAt(0);
            }
        }
    }
}