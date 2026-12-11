using Shop3.Hybrid.Classical;

namespace Shop3.Hybrid.Tests.Classical;

public class SearchStateTests
{
    [Fact] public void From_OrderAndDuplicatesIgnored() => Assert.Equal(SearchState.From([3, 1, 2]), SearchState.From([2, 3, 1, 1]));
    [Fact] public void With_DeletesThenAdds() => Assert.Equal([1, 4], SearchState.From([1, 2, 3]).With(deleted: [2, 3], added: [4]).Ids);
    [Fact] public void With_AddOfDeletedAtomKeepsIt() => Assert.Contains(3, SearchState.From([1, 3]).With(deleted: [3], added: [3]).Ids);
    [Fact] public void EqualStates_EqualHash() => Assert.Equal(SearchState.From([5, 9]).GetHashCode(), SearchState.From([9, 5]).GetHashCode());
}
