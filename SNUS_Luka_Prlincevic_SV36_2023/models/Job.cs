using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SNUS_Luka_Prlincevic_SV36_2023.models
{
    public class Job
    {
        public Guid Id { get; set; }
        public JobType Type { get; set; }
        public string Payload { get; set; }
        public int Priority { get; set; }

        // Kad je posao stigao
        public DateTime SubmittedAt { get; set; }
        
        //Kada je poceo trenutni pokusaj
        public DateTime AttemptStartedAt { get; set; }

        //Koji je pokusaj po redu
        public int RetryCount { get; set; }
        
        public Job Clone()
        {
            return new Job
            {
                Id = this.Id,
                Type = this.Type,
                Payload = this.Payload,
                Priority = this.Priority,
                SubmittedAt = this.SubmittedAt,
                AttemptStartedAt = this.AttemptStartedAt,
                RetryCount = this.RetryCount
            };
        }
    }
}
