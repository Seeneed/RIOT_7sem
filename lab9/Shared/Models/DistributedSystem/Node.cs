using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models.DistributedSystem
{
    public class Node
    {
        public int Id { get; set; }
        public NodeState State { get; set; } = NodeState.Available;
        public NodeRole Role { get; set; } = NodeRole.Follower;
        public DateTime LastHeartbeat { get; set; } = DateTime.UtcNow;
        public List<int> KnownNodes { get; set; } = new List<int>();

        public string GetStatus() => $"{State}";
        public string GetRole() => $"{Role}";
    }
}
