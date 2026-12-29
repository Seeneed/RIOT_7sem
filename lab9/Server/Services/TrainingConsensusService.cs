using FitnessCenter.Services;
using Microsoft.EntityFrameworkCore;
using Shared.Models;
using Shared.Models.DistributedSystem;

namespace Server.Services
{
    public class TrainingConsensusService
    {
        private readonly ConsensusService _consensusService;
        private readonly FitnessDbContext _primaryDb;
        private readonly FitnessReplicaDbContext _replicaDb;
        private readonly Action<string> _logAction;

        public TrainingConsensusService(
            ConsensusService consensusService,
            FitnessDbContext primaryDb,
            FitnessReplicaDbContext replicaDb,
            Action<string> logAction = null)
        {
            _consensusService = consensusService;
            _primaryDb = primaryDb;
            _replicaDb = replicaDb;
            _logAction = logAction ?? (msg => Console.WriteLine($"[TRAINING_CONSENSUS] {msg}"));
        }

        public async Task<(bool Success, string Message, ConsensusResult? Result)>
        ProposeTrainingStatusChangeAsync(int trainingId, TrainingStatus newStatus, string reason)
        {
            var training = await _primaryDb.Trainings.FindAsync(trainingId);
            if (training == null)
            {
                _logAction($"Training #{trainingId} not found in database");
                return (false, $"Training #{trainingId} not found", null);
            }

            var leader = _consensusService.GetCurrentLeader();
            if (leader == null)
            {
                _logAction("No leader available to propose status change");
                return (false, "No leader available", null);
            }

            var voteRequest = new VoteRequest
            {
                ProposedValue = (int)newStatus,
                Description = $"Change Training #{trainingId} status to {newStatus} (Reason: {reason})",
                LeaderId = leader.Id
            };

            var result = _consensusService.ConductVote(voteRequest);

            if (result.IsAchieved)
            {
                switch (newStatus)
                {
                    case TrainingStatus.Cancelled:
                        training.IsCancelled = true;
                        if (training.GetType().GetProperty("Status") != null)
                        {
                            training.GetType().GetProperty("Status")?.SetValue(training, "Cancelled");
                        }
                        _logAction($"Training #{trainingId} marked as cancelled in database");
                        break;

                    case TrainingStatus.Scheduled:
                        training.IsCancelled = false;
                        training.Date = DateTime.UtcNow.AddDays(1);
                        if (training.GetType().GetProperty("Status") != null)
                        {
                            training.GetType().GetProperty("Status")?.SetValue(training, "Scheduled");
                        }
                        _logAction($"Training #{trainingId} rescheduled in database");
                        break;

                    case TrainingStatus.InProgress:
                        training.IsCancelled = false;
                        if (training.GetType().GetProperty("Status") != null)
                        {
                            training.GetType().GetProperty("Status")?.SetValue(training, "InProgress");
                        }
                        _logAction($"Training #{trainingId} marked as in-progress");
                        break;

                    case TrainingStatus.Completed:
                        training.IsCancelled = false;
                        if (training.GetType().GetProperty("Status") != null)
                        {
                            training.GetType().GetProperty("Status")?.SetValue(training, "Completed");
                        }
                        _logAction($"Training #{trainingId} marked as completed");
                        break;
                }

                await _primaryDb.SaveChangesAsync();
                _logAction($"Training #{trainingId} changes saved to Primary DB");

                await ReplicateTrainingAsync(training);

                return (true, $"Training #{trainingId} status changed to {newStatus}", result);
            }
            else
            {
                _logAction($"Consensus not achieved for Training #{trainingId} status change");
                return (false, result.Message, result);
            }
        }

        public async Task<(bool Success, string Message)> BookTrainingWithConsensusAsync(
            int clientId, int trainerId, DateTime date)
        {
            var client = await _primaryDb.Clients.FindAsync(clientId);
            if (client == null)
            {
                return (false, $"Client #{clientId} not found");
            }

            var trainer = await _primaryDb.Trainers.FindAsync(trainerId);
            if (trainer == null)
            {
                return (false, $"Trainer #{trainerId} not found");
            }

            var resource = await _primaryDb.Resources.FirstOrDefaultAsync();
            if (resource == null || resource.AvailablePlaces <= 0)
            {
                return (false, "No available places");
            }

            var leader = _consensusService.GetCurrentLeader();
            if (leader == null)
            {
                return (false, "No leader available");
            }

            var voteRequest = new VoteRequest
            {
                ProposedValue = 1, 
                Description = $"Book training for Client #{clientId} with Trainer #{trainerId} on {date:yyyy-MM-dd HH:mm}",
                LeaderId = leader.Id
            };

            var result = _consensusService.ConductVote(voteRequest);

            if (result.IsAchieved)
            {
                var training = new Training
                {
                    ClientId = clientId,
                    TrainerId = trainerId,
                    Date = date,
                    IsCancelled = false
                };

                if (training.GetType().GetProperty("Status") != null)
                {
                    training.GetType().GetProperty("Status")?.SetValue(training, "Scheduled");
                }

                _primaryDb.Trainings.Add(training);

                resource.AvailablePlaces--;

                await _primaryDb.SaveChangesAsync();
                _logAction($"Training #{training.Id} booked and saved to Primary DB");

                await ReplicateTrainingAsync(training);

                _logAction($"Training booked successfully via consensus: Training #{training.Id}");
                return (true, $"Training #{training.Id} booked successfully");
            }
            else
            {
                _logAction($"Training booking rejected by consensus");
                return (false, $"Booking rejected: {result.Message}");
            }
        }

        public async Task<(bool Success, string Message)> CancelTrainingWithConsensusAsync(int trainingId)
        {
            var training = await _primaryDb.Trainings.FindAsync(trainingId);
            if (training == null)
            {
                return (false, $"Training #{trainingId} not found");
            }

            if (training.IsCancelled)
            {
                return (false, "Training already cancelled");
            }

            var leader = _consensusService.GetCurrentLeader();
            if (leader == null)
            {
                return (false, "No leader available");
            }

            var voteRequest = new VoteRequest
            {
                ProposedValue = 0, 
                Description = $"Cancel Training #{trainingId}",
                LeaderId = leader.Id
            };

            var result = _consensusService.ConductVote(voteRequest);

            if (result.IsAchieved)
            {
                training.IsCancelled = true;

                if (training.GetType().GetProperty("Status") != null)
                {
                    training.GetType().GetProperty("Status")?.SetValue(training, "Cancelled");
                }

                await _primaryDb.SaveChangesAsync();
                _logAction($"Training #{trainingId} cancelled and saved to Primary DB");

                await ReplicateTrainingAsync(training);

                _logAction($"Training #{trainingId} cancelled successfully via consensus");
                return (true, $"Training #{trainingId} cancelled successfully");
            }
            else
            {
                _logAction($"Training cancellation rejected by consensus");
                return (false, $"Cancellation rejected: {result.Message}");
            }
        }

        private async Task ReplicateTrainingAsync(Training training)
        {
            try
            {
                _logAction($"Starting replication of Training #{training.Id} to Replica DB...");

                var replicaTraining = await _replicaDb.Trainings.FindAsync(training.Id);

                if (replicaTraining != null)
                {
                    replicaTraining.IsCancelled = training.IsCancelled;
                    replicaTraining.Date = training.Date;
                    replicaTraining.ClientId = training.ClientId;
                    replicaTraining.TrainerId = training.TrainerId;

                    if (replicaTraining.GetType().GetProperty("Status") != null &&
                        training.GetType().GetProperty("Status") != null)
                    {
                        var statusValue = training.GetType().GetProperty("Status")?.GetValue(training);
                        replicaTraining.GetType().GetProperty("Status")?.SetValue(replicaTraining, statusValue);
                    }

                    _replicaDb.Trainings.Update(replicaTraining);
                    await _replicaDb.SaveChangesAsync();
                    _logAction($"Training #{training.Id} updated in Replica DB");
                }
                else
                {
                    string statusValue = "Scheduled";
                    if (training.GetType().GetProperty("Status") != null)
                    {
                        statusValue = training.GetType().GetProperty("Status")?.GetValue(training)?.ToString() ?? "Scheduled";
                    }

                    await _replicaDb.Database.ExecuteSqlInterpolatedAsync($@"
                SET IDENTITY_INSERT [Trainings] ON;
                INSERT INTO [Trainings] ([Id], [ClientId], [TrainerId], [Date], [IsCancelled], [Status])
                VALUES ({training.Id}, {training.ClientId}, {training.TrainerId}, {training.Date}, {training.IsCancelled}, {statusValue});
                SET IDENTITY_INSERT [Trainings] OFF;
            ");

                    _logAction($"Training #{training.Id} added to Replica DB");
                }

                _logAction($"Replication of Training #{training.Id} completed successfully");
            }
            catch (Exception ex)
            {
                _logAction($"ERROR: Failed to replicate Training #{training.Id} to Replica DB: {ex.Message}");
                throw;
            }
        }

        public async Task ReplicateAllTrainingsAsync()
        {
            try
            {
                _logAction("Starting full replication of all trainings to Replica DB...");

                var primaryTrainings = await _primaryDb.Trainings.ToListAsync();
                var replicaTrainings = await _replicaDb.Trainings.ToListAsync();

                int added = 0;
                int updated = 0;

                foreach (var training in primaryTrainings)
                {
                    var replicaTraining = replicaTrainings.FirstOrDefault(rt => rt.Id == training.Id);

                    if (replicaTraining != null)
                    {
                        replicaTraining.IsCancelled = training.IsCancelled;
                        replicaTraining.Date = training.Date;
                        replicaTraining.ClientId = training.ClientId;
                        replicaTraining.TrainerId = training.TrainerId;

                        if (replicaTraining.GetType().GetProperty("Status") != null &&
                            training.GetType().GetProperty("Status") != null)
                        {
                            var statusValue = training.GetType().GetProperty("Status")?.GetValue(training);
                            replicaTraining.GetType().GetProperty("Status")?.SetValue(replicaTraining, statusValue);
                        }

                        _replicaDb.Trainings.Update(replicaTraining);
                        updated++;
                    }
                    else
                    {
                        string statusValue = "Scheduled";
                        if (training.GetType().GetProperty("Status") != null)
                        {
                            statusValue = training.GetType().GetProperty("Status")?.GetValue(training)?.ToString() ?? "Scheduled";
                        }

                        await _replicaDb.Database.ExecuteSqlInterpolatedAsync($@"
                    SET IDENTITY_INSERT [Trainings] ON;
                    INSERT INTO [Trainings] ([Id], [ClientId], [TrainerId], [Date], [IsCancelled], [Status])
                    VALUES ({training.Id}, {training.ClientId}, {training.TrainerId}, {training.Date}, {training.IsCancelled}, {statusValue});
                    SET IDENTITY_INSERT [Trainings] OFF;
                ");

                        added++;
                    }
                }

                await _replicaDb.SaveChangesAsync();
                _logAction($"Full replication completed: {added} added, {updated} updated");
            }
            catch (Exception ex)
            {
                _logAction($"ERROR: Full replication failed: {ex.Message}");
                throw;
            }
        }
    }
}