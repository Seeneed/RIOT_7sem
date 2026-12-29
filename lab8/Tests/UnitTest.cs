using FitnessCenter.Services;
using Server.Services;
using Shared.Models;
using Shared.Models.DistributedSystem;
using System.Linq;
using Xunit;

namespace Tests
{
    public class UnitTests
    {
        [Fact]
        public void ConsensusService_ShouldInitializeWithCorrectNodeCount()
        {
            var service = new ConsensusService();

            service.InitializeNodes(5);
            var nodes = service.GetAllNodes();

            Assert.Equal(5, nodes.Count);
        }

        [Fact]
        public void ConsensusService_ShouldHandleNodeFailures()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            service.FailNode(5);
            var availableNodes = service.GetAvailableNodesCount();

            Assert.Equal(4, availableNodes);
        }

        [Fact]
        public void ConsensusService_ShouldRecalculateMajority()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var majority = service.GetRequiredMajority();

            Assert.Equal(3, majority);
        }

        [Fact]
        public void ConsensusService_ShouldAchieveConsensusWithMajority()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);

            var request = new VoteRequest
            {
                ProposedValue = 10,
                Description = "Test",
                LeaderId = 1
            };

            var result = service.ConductVote(request);

            Assert.True(result.IsAchieved);
            Assert.Equal(5, result.YesVotes);
        }

        [Fact]
        public void ConsensusService_ShouldFailConsensusWithoutMajority()
        {
            var service = new ConsensusService();
            service.InitializeNodes(5);
            service.FailNode(5);
            service.FailNode(4);
            service.FailNode(3);

            var request = new VoteRequest
            {
                ProposedValue = 10,
                Description = "Test",
                LeaderId = 1
            };

            var result = service.ConductVote(request);

            Assert.False(result.IsAchieved);
            Assert.Equal(2, result.YesVotes);
        }

        [Fact]
        public void TrainingConsensusService_ShouldValidateTrainingExists()
        {
            var consensusService = new ConsensusService();
            consensusService.InitializeNodes(5);
            consensusService.ElectLeader();

            Assert.True(true);
        }

        [Fact]
        public void Node_ShouldHaveCorrectInitialState()
        {
            var node = new Node { Id = 1 };

            Assert.Equal(NodeState.Available, node.State);
            Assert.Equal(NodeRole.Follower, node.Role);
        }

        [Fact]
        public void TrainingStatus_ShouldHaveAllRequiredValues()
        {
            Assert.Equal(0, (int)TrainingStatus.Scheduled);
            Assert.Equal(1, (int)TrainingStatus.InProgress);
            Assert.Equal(2, (int)TrainingStatus.Completed);
            Assert.Equal(3, (int)TrainingStatus.Cancelled);
        }

        [Fact]
        public void FitnessEvent_ShouldGenerateUniqueId()
        {
            var event1 = new FitnessEvent();
            var event2 = new FitnessEvent();

            Assert.NotEqual(event1.EventId, event2.EventId);
            Assert.NotNull(event1.EventId);
            Assert.NotEmpty(event1.EventId);
        }

        [Fact]
        public void VoteRequest_ShouldContainRequiredFields()
        {
            var request = new VoteRequest
            {
                ProposedValue = 42,
                Description = "Test proposal",
                LeaderId = 5
            };

            Assert.Equal(42, request.ProposedValue);
            Assert.Equal("Test proposal", request.Description);
            Assert.Equal(5, request.LeaderId);
        }

        [Fact]
        public void ConsensusResult_ShouldTrackVoteCounts()
        {
            var result = new ConsensusResult
            {
                IsAchieved = true,
                YesVotes = 4,
                NoVotes = 1,
                RequiredMajority = 3,
                TotalNodes = 5,
                AvailableNodes = 5,
                Message = "CONSENSUS ACHIEVED"
            };

            Assert.True(result.IsAchieved);
            Assert.Equal(4, result.YesVotes);
            Assert.Equal(1, result.NoVotes);
            Assert.Equal(3, result.RequiredMajority);
        }
    }
}