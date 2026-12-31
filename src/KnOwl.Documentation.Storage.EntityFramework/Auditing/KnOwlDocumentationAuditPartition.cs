using KnOwl.Auditing.Storage;
using KnOwl.Documentation.Storage.EntityFramework.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Documentation.Storage.EntityFramework.Auditing;

/// <summary>Uses isolated contexts for retained documentation audit evidence.</summary>
internal sealed class KnOwlDocumentationAuditPartition(DbContextOptions<KnOwlDocumentationDbContext> options)
    : KnOwlEfAuditPartition<KnOwlDocumentationDbContext>(() => new KnOwlDocumentationDbContext(options));
