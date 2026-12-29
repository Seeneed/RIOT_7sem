using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models
{
    public class Client
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
    }
    public class Trainer
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Specialization { get; set; } = string.Empty;
    }
    public class Membership
    {
        public int Id { get; set; }
        public int ClientId { get; set; }
        public string Type { get; set; } = string.Empty;
        public decimal Price { get; set; }
    }
    public class Training
    {
        public int Id { get; set; }
        public int ClientId { get; set; }
        public int TrainerId { get; set; }
        public DateTime Date { get; set; }
        public bool IsCancelled { get; set; } = false;
        public string Status { get; set; } = "Scheduled";
    }
    public class Payment
    {
        public int Id { get; set; }
        public int ClientId { get; set; }
        public decimal Amount { get; set; }
        public DateTime PaymentDate { get; set; }
    }
    public class ErrorResponse
    {
        public string Message { get; set; } = string.Empty;
    }

    public class TimeResponse
    {
        public DateTime ServerTime { get; set; }
    }
    public class FitnessResource
    {
        public int Id { get; set; }
        public int AvailablePlaces { get; set; } = 1;
    }
    public class FitnessDbContext : DbContext
    {
        public DbSet<Client> Clients => Set<Client>();
        public DbSet<Trainer> Trainers => Set<Trainer>();
        public DbSet<Membership> Memberships => Set<Membership>();
        public DbSet<Training> Trainings => Set<Training>();
        public DbSet<Payment> Payments => Set<Payment>();
        public DbSet<FitnessResource> Resources => Set<FitnessResource>();

        public FitnessDbContext(DbContextOptions<FitnessDbContext> options) : base(options) { }
    }
    public class FitnessReplicaDbContext : DbContext
    {
        public DbSet<Client> Clients => Set<Client>();
        public DbSet<Trainer> Trainers => Set<Trainer>();
        public DbSet<Membership> Memberships => Set<Membership>();
        public DbSet<Training> Trainings => Set<Training>();
        public DbSet<Payment> Payments => Set<Payment>();
        public DbSet<FitnessResource> Resources => Set<FitnessResource>();

        public FitnessReplicaDbContext(DbContextOptions<FitnessReplicaDbContext> options) : base(options) { }
    }
}