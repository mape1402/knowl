using KnOwl.Auditing.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Auditing;

/// <summary>Reads and appends Control Plane audit using a fresh host-configured context.</summary>
internal sealed class KnOwlControlPlaneAuditPartition(DbContextOptions<KnOwlDbContext> options)
    : KnOwlEfAuditPartition<KnOwlDbContext>(() => new KnOwlDbContext(options));
