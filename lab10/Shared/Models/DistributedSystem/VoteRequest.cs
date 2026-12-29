using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models.DistributedSystem
{
    public class VoteRequest
    {
        public int ProposedValue { get; set; }
        public string Description { get; set; } = string.Empty;
        public int LeaderId { get; set; }
    }
}
