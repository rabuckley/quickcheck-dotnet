namespace QuickCheck;

/// <summary>Identifies why a generator or property discarded a whole example.</summary>
public enum DiscardReason
{
    /// <summary>An assumption failed.</summary>
    Assumption,

    /// <summary>No candidate passed the filter.</summary>
    Filter,

    /// <summary>A set could not reach its minimum size.</summary>
    DistinctElement,

    /// <summary>A dictionary could not reach its minimum size.</summary>
    DistinctKey,

    /// <summary>No candidate command met its precondition.</summary>
    CommandPrecondition,

    /// <summary>A draw would exceed the nesting limit.</summary>
    DepthLimit,

    /// <summary>Another choice would exceed the limit.</summary>
    ChoiceLimit
}
