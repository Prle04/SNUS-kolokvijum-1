using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SNUS_Luka_Prlincevic_SV36_2023.models
{
    public class JobAttemptResult
    {
        public bool Success { get; set; }
        public bool IsLastAttempt { get; set; }
        public int? Result { get; set; }
        public Exception? Exception { get; set; }
        public JobExecutionInfo ExecutionInfo { get; set; } = null!;
    }
}
