using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SNUS_Luka_Prlincevic_SV36_2023.models
{
    public class SystemConfig
    {
        public int WorkerCount { get; set; }
        public int MaxQueueSize { get; set; }
        public string LogFilePath { get; set; }
        public string ReportsFolderPath { get; set; }
    }
}
