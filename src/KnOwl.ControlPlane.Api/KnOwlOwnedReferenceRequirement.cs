namespace KnOwl.ControlPlane.Api;

/// <summary>Marks an endpoint's authoritative stored-reference lookup without accepting an owner from a request.</summary>
internal sealed record KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind Kind, string ParameterName = "id");
