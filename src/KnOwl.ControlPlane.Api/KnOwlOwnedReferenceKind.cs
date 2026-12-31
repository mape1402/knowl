namespace KnOwl.ControlPlane.Api;

/// <summary>Identifies a stored reference whose actual definition must be resolved after the operation permission passes.</summary>
internal enum KnOwlOwnedReferenceKind { Review, EventVersion, CommandVersion, Release, ArtifactSelection }
