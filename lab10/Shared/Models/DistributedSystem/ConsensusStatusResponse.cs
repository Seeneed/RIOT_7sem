namespace Shared.Models.DistributedSystem
{
    public class ConsensusStatusResponse
    {
        public int TotalNodes { get; set; }
        public int AvailableNodes { get; set; }
        public int RequiredMajority { get; set; }
        public bool CanAchieveConsensus { get; set; }
        public Node? CurrentLeader { get; set; }
        public List<Node>? Nodes { get; set; }
    }
}