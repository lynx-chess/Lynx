using NUnit.Framework;

namespace Lynx.Test;

[Category(Categories.Configuration)]
[NonParallelizable]
public unsafe class SearchTablesPinnedTest
{
    private const int Depth = 10;
    private const int MovesSearched = 10;

    [SetUp]
    public void ApplyPendingChanges() => Searcher.RebuildStaticTables();

    [Test]
    public void SetOptionRefreshesSearchTables()
    {
        var originalLMRDivisorQuiet = Configuration.EngineSettings.LMR_Divisor_Quiet;
        var originalHistoryBonusConstant = Configuration.EngineSettings.History_Bonus_Constant;
        var originalTables = TakeSnapshot();

        try
        {
            // Double param, scaled x100
            SetOption(nameof(EngineSettings.LMR_Divisor_Quiet), 300);
            Assert.AreEqual(3.0, Configuration.EngineSettings.LMR_Divisor_Quiet);

            // Int param
            SetOption(nameof(EngineSettings.History_Bonus_Constant), 1);
            Assert.AreEqual(1, Configuration.EngineSettings.History_Bonus_Constant);

            // Pending until ucinewgame: a single rebuild for both
            CollectionAssert.AreEqual(originalTables, TakeSnapshot());
            Searcher.RebuildStaticTables();

            var expectedReduction = Convert.ToInt32(Math.Round(
                EvaluationConstants.LMRScaleFactor
                * (Configuration.EngineSettings.LMR_Base_Quiet + (Math.Log(MovesSearched) * Math.Log(Depth) / 3.0))));
            Assert.AreEqual(expectedReduction, SearchTablesPinned.QuietLMRReduction(Depth, MovesSearched));

            var expectedBonus = Math.Min(
                Configuration.EngineSettings.History_Bonus_MaxIncrement,
                1
                + (Configuration.EngineSettings.History_Bonus_Linear * Depth)
                + (Configuration.EngineSettings.History_Bonus_Quadratic * Depth * Depth));
            Assert.AreEqual(expectedBonus, SearchTablesPinned.HistoryBonus[Depth]);

            var refreshedTables = TakeSnapshot();
            CollectionAssert.AreNotEqual(originalTables, refreshedTables);

            // Nothing pending after the rebuild: a change made without setoption would show up if there were another one
            Configuration.EngineSettings.History_Bonus_Constant = 2;
            Searcher.RebuildStaticTables();
            CollectionAssert.AreEqual(refreshedTables, TakeSnapshot());
        }
        finally
        {
            Configuration.EngineSettings.LMR_Divisor_Quiet = originalLMRDivisorQuiet;
            Configuration.EngineSettings.History_Bonus_Constant = originalHistoryBonusConstant;
            SearchTablesPinned.Refresh();
        }

        CollectionAssert.AreEqual(originalTables, TakeSnapshot());
    }

    /// <summary>
    /// fastchess sends the same setoption commands before every game
    /// </summary>
    [Test]
    public void SetOptionWithSameValueDoesNotRequireRefresh()
    {
        var originalHistoryBonusConstant = Configuration.EngineSettings.History_Bonus_Constant;
        var originalTables = TakeSnapshot();

        try
        {
            // Changed without setoption, so that an unexpected rebuild would show up in the tables
            Configuration.EngineSettings.History_Bonus_Constant = 1;

            // Same values: int param and double param, scaled x100
            SetOption(nameof(EngineSettings.History_Bonus_Constant), 1);
            SetOption(nameof(EngineSettings.LMR_Divisor_Quiet), (int)SPSAAttributeHelpers.ScaleDouble(Configuration.EngineSettings.LMR_Divisor_Quiet));

            Searcher.RebuildStaticTables();
            CollectionAssert.AreEqual(originalTables, TakeSnapshot());
        }
        finally
        {
            Configuration.EngineSettings.History_Bonus_Constant = originalHistoryBonusConstant;
            SearchTablesPinned.Refresh();
        }
    }

    [Test]
    public void RefreshWithoutChangesKeepsSearchTables()
    {
        var originalTables = TakeSnapshot();

        SearchTablesPinned.Refresh();

        CollectionAssert.AreEqual(originalTables, TakeSnapshot());
    }

    private static void SetOption(string name, int value)
    {
        var command = $"setoption name {name} value {value}".AsSpan();
        Span<Range> commandItems = stackalloc Range[5];
        var length = command.Split(commandItems, ' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.IsTrue(SPSAAttributeHelpers.ParseUCIOption(command, commandItems, command[commandItems[2]], length));
    }

    private static List<int> TakeSnapshot()
    {
        var tables = new List<int>();

        for (int depth = 0; depth < SearchTablesPinned.DepthCount; ++depth)
        {
            tables.Add(SearchTablesPinned.HistoryBonus[depth]);
            tables.Add(SearchTablesPinned.HistoryMalus[depth]);

            for (int movesSearched = 0; movesSearched < Constants.MaxNumberOfPseudolegalMovesInAPosition; ++movesSearched)
            {
                tables.Add(SearchTablesPinned.QuietLMRReduction(depth, movesSearched));
                tables.Add(SearchTablesPinned.NoisyLMRReduction(depth, movesSearched));
            }
        }

        return tables;
    }
}
