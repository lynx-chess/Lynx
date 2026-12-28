using NUnit.Framework;

namespace Lynx.Test;

[Category(Categories.Configuration)]
[NonParallelizable]
public class ZobristTable50mrRefreshTest
{
    [SetUp]
    public void ApplyPendingChanges() => Searcher.RebuildStaticTables();

    [Test]
    public void SetOptionRefreshes50mrTable()
    {
        const int start = 30;
        const int step = 4;

        var originalStart = Configuration.EngineSettings.TT_50MR_Start;
        var originalStep = Configuration.EngineSettings.TT_50MR_Step;
        var originalTable = TakeSnapshot();

        try
        {
            SetOption(nameof(EngineSettings.TT_50MR_Start), start);
            SetOption(nameof(EngineSettings.TT_50MR_Step), step);

            // Pending until ucinewgame
            CollectionAssert.AreEqual(originalTable, TakeSnapshot());
            Searcher.RebuildStaticTables();

            var table = TakeSnapshot();
            CollectionAssert.AreNotEqual(originalTable, table);

            // The value for the first half moves is drawn before the settings are used
            Assert.AreEqual(originalTable[0], table[0]);

            for (int i = 1; i < table.Count; ++i)
            {
                if (i >= start && (i - start) % step == 0)
                {
                    Assert.AreNotEqual(table[i - 1], table[i], $"Half moves {i}");
                }
                else
                {
                    Assert.AreEqual(table[i - 1], table[i], $"Half moves {i}");
                }
            }
        }
        finally
        {
            Configuration.EngineSettings.TT_50MR_Start = originalStart;
            Configuration.EngineSettings.TT_50MR_Step = originalStep;
            ZobristTable.Refresh50mrTable();
        }

        CollectionAssert.AreEqual(originalTable, TakeSnapshot());
    }

    [Test]
    public void RefreshWithoutChangesKeeps50mrTable()
    {
        var originalTable = TakeSnapshot();

        ZobristTable.Refresh50mrTable();

        CollectionAssert.AreEqual(originalTable, TakeSnapshot());
    }

    [Test]
    public void ZeroStepIsClamped()
    {
        var originalStep = Configuration.EngineSettings.TT_50MR_Step;
        var originalTable = TakeSnapshot();

        try
        {
            SetOption(nameof(EngineSettings.TT_50MR_Step), 0);

            // Without the clamp, the refresh never ends
            Assert.IsTrue(
                Task.Run(Searcher.RebuildStaticTables).Wait(TimeSpan.FromSeconds(30)),
                "Refresh didn't finish");

            var table = TakeSnapshot();

            for (int i = Configuration.EngineSettings.TT_50MR_Start; i < table.Count; ++i)
            {
                Assert.AreNotEqual(table[i - 1], table[i], $"Half moves {i}");
            }
        }
        finally
        {
            Configuration.EngineSettings.TT_50MR_Step = originalStep;
            ZobristTable.Refresh50mrTable();
        }

        CollectionAssert.AreEqual(originalTable, TakeSnapshot());
    }

    private static void SetOption(string name, int value)
    {
        var command = $"setoption name {name} value {value}".AsSpan();
        Span<Range> commandItems = stackalloc Range[5];
        var length = command.Split(commandItems, ' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.IsTrue(SPSAAttributeHelpers.ParseUCIOption(command, commandItems, command[commandItems[2]], length));
    }

    private static List<ulong> TakeSnapshot()
    {
        var table = new List<ulong>(Constants.HalfMovesCounterLength);

        for (int halfMoves = 0; halfMoves < Constants.HalfMovesCounterLength; ++halfMoves)
        {
            table.Add(ZobristTable.HalfMovesWithoutCaptureOrPawnMoveHash(halfMoves));
        }

        return table;
    }
}
