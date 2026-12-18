using NUnit.Framework;

namespace Lynx.Test;

[Category(Categories.Configuration)]
[NonParallelizable]
public unsafe class SearchTablesPinnedTest
{
    private const int Depth = 10;
    private const int MovesSearched = 10;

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

            var expectedReduction = Convert.ToInt32(Math.Round(
                EvaluationConstants.LMRScaleFactor
                * (Configuration.EngineSettings.LMR_Base_Quiet + (Math.Log(MovesSearched) * Math.Log(Depth) / 3.0))));
            Assert.AreEqual(expectedReduction, SearchTablesPinned.QuietLMRReduction(Depth, MovesSearched));

            // Int param
            SetOption(nameof(EngineSettings.History_Bonus_Constant), 1);
            Assert.AreEqual(1, Configuration.EngineSettings.History_Bonus_Constant);

            var expectedBonus = Math.Min(
                Configuration.EngineSettings.History_Bonus_MaxIncrement,
                1
                + (Configuration.EngineSettings.History_Bonus_Linear * Depth)
                + (Configuration.EngineSettings.History_Bonus_Quadratic * Depth * Depth));
            Assert.AreEqual(expectedBonus, SearchTablesPinned.HistoryBonus[Depth]);

            CollectionAssert.AreNotEqual(originalTables, TakeSnapshot());
        }
        finally
        {
            Configuration.EngineSettings.LMR_Divisor_Quiet = originalLMRDivisorQuiet;
            Configuration.EngineSettings.History_Bonus_Constant = originalHistoryBonusConstant;
            SearchTablesPinned.Refresh();
        }

        CollectionAssert.AreEqual(originalTables, TakeSnapshot());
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
