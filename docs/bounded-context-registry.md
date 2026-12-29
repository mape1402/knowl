# Bounded context and service registry

The KnOwl Control Plane stores bounded context versions and service versions. Each
registration names an owner team and lifecycle. A service version belongs to a
specific bounded context version and names its registered runtime environments
using their existing KnOwl environment IDs. The same service key may occur in
different bounded contexts. Within a bounded context version, the service key and
version identify one registration.

In an EF-backed Control Plane host, use `IBoundedContextRegistryRepository` to
register context and service versions and assign an owner to an existing numbered
event or command version. Pass the bounded context ID for context ownership.
For service ownership, also pass the service registration ID in that context.
After an assignment, the contract resolves to that owner team and registered
version. The service's owner team is explicit even when it belongs to a context
owned by another team.

Consumers use `IBoundedContextRegistry` from `KnOwl.Contracts.Registry`. It
resolves a context by key and version, a service by context registration ID, key,
and version, and contract ownership by contract type, key, and version. Each
lookup is exact. An existing unregistered contract has no registry owner. If an
event or command key and version matches multiple legacy definitions, lookup
fails with an ambiguity error. A command's ownership applies to its logical
contract, including any reply schema.

EF storage registers both interfaces. The SQL Server sample host includes the
registry schema migration. Other SQL Server hosts with their own migrations
can generate the equivalent schema from `KnOwlDbContext`. Existing contract
records require no ownership backfill.
