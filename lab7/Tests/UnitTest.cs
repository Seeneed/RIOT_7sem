using FitnessCenter.Services;
using Server.Services;
using Shared.Models;
using Shared.Models.DistributedSystem;
using System.Linq;
using Xunit;

namespace Tests
{
    public class FitnessApiTests
    {
        [Fact]
        public void Node_Creation_ShouldHaveCorrectInitialState()
        {
            var node = new Node { Id = 1 };

            Assert.Equal(1, node.Id);
            Assert.Equal(NodeState.Available, node.State);
            Assert.Equal(NodeRole.Follower, node.Role);
        }

        [Fact]
        public void ConsensusService_InitializeNodes_ShouldCreateCorrectCount()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var nodes = service.GetAllNodes();

            Assert.Equal(5, nodes.Count);
            Assert.All(nodes, n => Assert.Equal(NodeState.Available, n.State));
            Assert.All(nodes, n => Assert.Equal(NodeRole.Follower, n.Role));
        }

        [Fact]
        public void ConsensusService_ElectLeader_ShouldSelectHighestAvailableId()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var leaderId = service.ElectLeader();

            Assert.Equal(5, leaderId);
            var leader = service.GetNode(leaderId);
            Assert.Equal(NodeRole.Leader, leader.Role);
            Assert.Equal(NodeState.Available, leader.State);
        }

        [Fact]
        public void ConsensusService_ElectLeader_ExcludeFailedNodes()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.FailNode(5);
            service.FailNode(4);

            var leaderId = service.ElectLeader();

            Assert.Equal(3, leaderId);
        }

        [Fact]
        public void ConsensusService_FailNode_ShouldChangeState()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var result = service.FailNode(3);

            Assert.True(result);
            var node = service.GetNode(3);
            Assert.Equal(NodeState.Failed, node.State);
        }

        [Fact]
        public void ConsensusService_RecoverNode_ShouldRestoreAvailability()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.FailNode(2);

            service.RecoverNode(2);

            var node = service.GetNode(2);
            Assert.Equal(NodeState.Available, node.State);
            Assert.Equal(NodeRole.Follower, node.Role);
        }

        [Fact]
        public void ConsensusService_SendHeartbeat_ShouldUpdateTimestamp()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var beforeHeartbeat = service.GetNode(2).LastHeartbeat;
            System.Threading.Thread.Sleep(10);

            service.SendHeartbeat(1, 2);

            var afterHeartbeat = service.GetNode(2).LastHeartbeat;
            Assert.True(afterHeartbeat > beforeHeartbeat);
        }

        [Fact]
        public void ConsensusService_GetRequiredMajority_ShouldCalculateCorrectly()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var majority = service.GetRequiredMajority();

            Assert.Equal(3, majority);
        }

        [Fact]
        public void ConsensusService_ConductVote_AllAvailable_ShouldAchieveConsensus()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var request = new VoteRequest
            {
                ProposedValue = 10,
                Description = "Test",
                LeaderId = 5
            };

            var result = service.ConductVote(request);

            Assert.True(result.IsAchieved);
            Assert.Equal(5, result.YesVotes);
            Assert.Equal(0, result.NoVotes);
            Assert.Equal(3, result.RequiredMajority);
            Assert.Equal(5, result.TotalNodes);
            Assert.Equal(5, result.AvailableNodes);
            Assert.Equal("CONSENSUS ACHIEVED", result.Message);
        }

        [Fact]
        public void ConsensusService_ConductVote_OneFailed_ShouldAchieveConsensus()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.FailNode(5);

            var request = new VoteRequest
            {
                ProposedValue = 15,
                Description = "Test",
                LeaderId = 4
            };

            var result = service.ConductVote(request);

            Assert.True(result.IsAchieved);
            Assert.Equal(4, result.YesVotes);
            Assert.Equal(3, result.RequiredMajority);
        }

        [Fact]
        public void ConsensusService_ConductVote_TwoFailed_ShouldAchieveConsensus()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.FailNode(5);
            service.FailNode(4);

            var request = new VoteRequest
            {
                ProposedValue = 20,
                Description = "Test",
                LeaderId = 3
            };

            var result = service.ConductVote(request);

            Assert.True(result.IsAchieved);
            Assert.Equal(3, result.YesVotes);
            Assert.Equal(3, result.RequiredMajority);
        }

        [Fact]
        public void ConsensusService_ConductVote_ThreeFailed_ShouldNotAchieveConsensus()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.FailNode(5);
            service.FailNode(4);
            service.FailNode(3);

            var request = new VoteRequest
            {
                ProposedValue = 25,
                Description = "Test",
                LeaderId = -1
            };

            var result = service.ConductVote(request);

            Assert.False(result.IsAchieved);
            Assert.Equal(2, result.YesVotes);
            Assert.Equal(3, result.RequiredMajority);
            Assert.Equal("CONSENSUS NOT ACHIEVED - Insufficient majority", result.Message);
        }

        [Fact]
        public void ConsensusService_ReElectionAfterLeaderFailure_ShouldSelect
            ()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var firstLeader = service.ElectLeader();
            Assert.Equal(5, firstLeader);

            service.FailNode(5);

            var newLeader = service.ElectLeader();
            Assert.Equal(4, newLeader);

            var leaderNode = service.GetNode(newLeader);
            Assert.Equal(NodeRole.Leader, leaderNode.Role);
            Assert.Equal(NodeState.Available, leaderNode.State);
        }

        [Fact]
        public void ConsensusService_GetCurrentLeader_ShouldReturnActiveLeader()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.ElectLeader();

            var leader = service.GetCurrentLeader();

            Assert.NotNull(leader);
            Assert.Equal(5, leader.Id);
            Assert.Equal(NodeRole.Leader, leader.Role);
        }

        [Fact]
        public void ConsensusService_GetCurrentLeader_ShouldReturnNullIfLeaderFailed()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.ElectLeader();
            service.FailNode(5);

            var leader = service.GetCurrentLeader();

            Assert.Null(leader);
        }

        [Fact]
        public void ConsensusService_GetAvailableNodesCount_ShouldExcludeFailed()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.FailNode(5);
            service.FailNode(4);

            var count = service.GetAvailableNodesCount();

            Assert.Equal(3, count);
        }

        [Fact]
        public void ConsensusService_ResetAllNodes_ShouldRestoreInitialState()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.ElectLeader();
            service.FailNode(5);
            service.FailNode(3);

            service.ResetAllNodes();

            var nodes = service.GetAllNodes();
            Assert.All(nodes, n => Assert.Equal(NodeState.Available, n.State));
            Assert.All(nodes, n => Assert.Equal(NodeRole.Follower, n.Role));
        }

        [Fact]
        public void Node_KnownNodes_ShouldContainOtherNodeIds()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var node = service.GetNode(3);

            Assert.Contains(1, node.KnownNodes);
            Assert.Contains(2, node.KnownNodes);
            Assert.DoesNotContain(3, node.KnownNodes);
            Assert.Contains(4, node.KnownNodes);
            Assert.Contains(5, node.KnownNodes);
        }
    }
}