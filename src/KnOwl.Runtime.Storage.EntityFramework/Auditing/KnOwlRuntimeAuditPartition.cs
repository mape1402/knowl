using KnOwl.Auditing.Storage;
using KnOwl.Runtime.Storage.EntityFramework.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Runtime.Storage.EntityFramework.Auditing;

/// <summary>Uses isolated contexts for retained runtime audit evidence.</summary>
internal sealed class KnOwlRuntimeAuditPartition(DbContextOptions<KnOwlRuntimeDbContext> options)
    : KnOwlEfAuditPartition<KnOwlRuntimeDbContext>(() => new KnOwlRuntimeDbContext(options));
