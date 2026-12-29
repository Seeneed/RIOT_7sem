using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models.DistributedSystem
{
    public class VoteResponse
    {
        public int NodeId { get; set; }
        public bool Vote { get; set; }
        public string Reason { get; set; } = string.Empty;
    }
}
