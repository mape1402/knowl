namespace KnOwl.Contracts.Registry;

/// <summary>Why a runtime observation does not match the recorded map.</summary>
public enum RuntimeLineageDriftKind { UnknownSource, UnknownTarget, UndeclaredRelationship, UnlinkedChild }

/// <summary>An observed relationship and the reasons it cannot be matched to the designed map.</summary>
public sealed record RuntimeLineageDrift(BackendMapEdge Observation, IReadOnlyList<RuntimeLineageDriftKind> Reasons);

/// <summary>Comparison only: matching and unmatched observations are kept separate from the designed map.</summary>
public sealed record RuntimeLineageReconciliation(IReadOnlyList<BackendMapEdge> Matched, IReadOnlyList<RuntimeLineageDrift> Drift);
