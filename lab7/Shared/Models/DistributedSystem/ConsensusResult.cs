using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models.DistributedSystem
{
    public class ConsensusResult
    {
        public bool IsAchieved { get; set; }
        public int YesVotes { get; set; }
        public int NoVotes { get; set; }
        public int RequiredMajority { get; set; }
        public int TotalNodes { get; set; }
        public int AvailableNodes { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
