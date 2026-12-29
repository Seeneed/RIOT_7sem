using Shared.Models.DistributedSystem;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace FitnessCenter.Services
{
    public class ConsensusService
    {
        private readonly ConcurrentDictionary<int, Node> _nodes = new();
        private readonly object _lock = new();
        private readonly Action<string> _logAction;

        public ConsensusService(Action<string> logAction = null)
        {
            _logAction = logAction ?? (msg => Console.WriteLine($"[CONSENSUS] {msg}"));
        }

        public void InitializeNodes(int count = 5)
        {
            lock (_lock)
            {
                _nodes.Clear();
                for (int i = 1; i <= count; i++)
                {
                    _nodes[i] = new Node
                    {
                        Id = i,
                        State = NodeState.Available,
                        Role = NodeRole.Follower,
                        KnownNodes = Enumerable.Range(1, count).Where(x => x != i).ToList()
                    };
                    _logAction($"Node {i} initialized: AVAILABLE, FOLLOWER");
                }
            }
        }

        public List<Node> GetAllNodes()
        {
            lock (_lock)
            {
                return _nodes.Values.ToList();
            }
        }

        public Node? GetNode(int id)
        {
            lock (_lock)
            {
                return _nodes.TryGetValue(id, out var node) ? node : null;
            }
        }

        public int ElectLeader()
        {
            lock (_lock)
            {
                var availableNodes = _nodes.Values
                    .Where(n => n.State == NodeState.Available)
                    .OrderByDescending(n => n.Id)
                    .ToList();

                if (availableNodes.Count == 0)
                {
                    _logAction("Election failed: No available nodes");
                    return -1;
                }

                var newLeader = availableNodes[0];

                foreach (var node in _nodes.Values)
                {
                    node.Role = NodeRole.Follower;
                }

                newLeader.Role = NodeRole.Leader;
                _logAction($"Node {newLeader.Id} elected as LEADER (was FOLLOWER)");

                return newLeader.Id;
            }
        }

        public bool FailNode(int nodeId)
        {
            lock (_lock)
            {
                if (_nodes.TryGetValue(nodeId, out var node))
                {
                    node.State = NodeState.Failed;
                    node.LastHeartbeat = DateTime.MinValue;
                    _logAction($"Node {nodeId} state changed: AVAILABLE -> FAILED");
                    return true;
                }
                return false;
            }
        }

        public bool RecoverNode(int nodeId)
        {
            lock (_lock)
            {
                if (_nodes.TryGetValue(nodeId, out var node))
                {
                    node.State = NodeState.Available;
                    node.LastHeartbeat = DateTime.UtcNow;
                    node.Role = NodeRole.Follower;
                    _logAction($"Node {nodeId} recovered: FAILED -> AVAILABLE, role set to FOLLOWER");
                    return true;
                }
                return false;
            }
        }

        public bool SendHeartbeat(int fromNodeId, int toNodeId)
        {
            lock (_lock)
            {
                if (!_nodes.TryGetValue(toNodeId, out var targetNode))
                {
                    _logAction($"Heartbeat from Node {fromNodeId} to Node {toNodeId}: Node not found");
                    return false;
                }

                if (targetNode.State != NodeState.Available)
                {
                    _logAction($"Heartbeat from Node {fromNodeId} to Node {toNodeId}: NO RESPONSE (node is FAILED)");
                    return false;
                }

                targetNode.LastHeartbeat = DateTime.UtcNow;
                _logAction($"Heartbeat from Node {fromNodeId} to Node {toNodeId}: ALIVE");
                return true;
            }
        }

        public List<int> CheckHeartbeatTimeout(int timeoutSeconds = 5)
        {
            lock (_lock)
            {
                var failedNodes = new List<int>();
                var threshold = DateTime.UtcNow.AddSeconds(-timeoutSeconds);

                foreach (var node in _nodes.Values.Where(n => n.State == NodeState.Available))
                {
                    if (node.LastHeartbeat < threshold)
                    {
                        node.State = NodeState.Failed;
                        failedNodes.Add(node.Id);
                        _logAction($"Node {node.Id} heartbeat timeout: marked as FAILED");
                    }
                }

                return failedNodes;
            }
        }

        public int GetAvailableNodesCount()
        {
            lock (_lock)
            {
                return _nodes.Count(n => n.Value.State == NodeState.Available);
            }
        }

        public int GetRequiredMajority()
        {
            lock (_lock)
            {
                int totalNodes = _nodes.Count;
                return (totalNodes / 2) + 1;
            }
        }

        public ConsensusResult ConductVote(VoteRequest request)
        {
            lock (_lock)
            {
                var allNodes = _nodes.Values.ToList(); 

                int totalNodes = allNodes.Count;
                int availableCount = allNodes.Count(n => n.State == NodeState.Available);
                int requiredMajority = GetRequiredMajority();

                _logAction($"Vote started: ProposedValue={request.ProposedValue}, Description='{request.Description}'");
                _logAction($"Available nodes: {availableCount}/{totalNodes}, Required majority: {requiredMajority}");

                var votes = new List<VoteResponse>();
                int yesVotes = 0;
                int noVotes = 0;

                foreach (var node in allNodes)  
                {
                    bool vote = node.State == NodeState.Available;

                    votes.Add(new VoteResponse
                    {
                        NodeId = node.Id,
                        Vote = vote,
                        Reason = vote ? "Node available" : "Node unavailable (FAILED)"
                    });

                    if (vote)
                    {
                        yesVotes++;
                        _logAction($"Node {node.Id} -> YES");
                    }
                    else
                    {
                        noVotes++;
                        _logAction($"Node {node.Id} -> NO (FAILED)");
                    }
                }

                bool consensusAchieved = yesVotes >= requiredMajority;

                _logAction($"Vote result: YES={yesVotes}, NO={noVotes}, Majority={requiredMajority}");

                if (consensusAchieved)
                {
                    _logAction("CONSENSUS ACHIEVED");
                }
                else
                {
                    _logAction("CONSENSUS NOT ACHIEVED - Insufficient majority");
                }

                return new ConsensusResult
                {
                    IsAchieved = consensusAchieved,
                    YesVotes = yesVotes,
                    NoVotes = noVotes,
                    RequiredMajority = requiredMajority,
                    TotalNodes = totalNodes,
                    AvailableNodes = availableCount,
                    Message = consensusAchieved
                        ? "CONSENSUS ACHIEVED"
                        : "CONSENSUS NOT ACHIEVED - Insufficient majority"
                };
            }
        }

        public Node? GetCurrentLeader()
        {
            lock (_lock)
            {
                return _nodes.Values.FirstOrDefault(n => n.Role == NodeRole.Leader && n.State == NodeState.Available);
            }
        }

        public void ResetAllNodes()
        {
            lock (_lock)
            {
                foreach (var node in _nodes.Values)
                {
                    node.State = NodeState.Available;
                    node.Role = NodeRole.Follower;
                    node.LastHeartbeat = DateTime.UtcNow;
                }
                _logAction("All nodes reset to initial state");
            }
        }
    }
}