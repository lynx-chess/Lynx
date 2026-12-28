using Lynx.Model;
using Moq;
using NUnit.Framework;
using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Lynx.Test;

public abstract class BaseTest
{
    protected const int DefaultSearchDepth = 10;

    private static readonly ConcurrentDictionary<string, ConcurrentBag<TranspositionTable>> _transpositionTables = new();

    protected BaseTest()
    {
        Configuration.EngineSettings.TranspositionTableSize = 32;
    }

    [TearDown]
    public void ReleaseTranspositionTables()
    {
        if (_transpositionTables.TryRemove(TestContext.CurrentContext.Test.ID, out var transpositionTables))
        {
            foreach (var tt in transpositionTables)
            {
                tt.Release();
            }
        }
    }

    protected static SearchResult TestBestMove(string fen, string[]? allowedUCIMoveString, string[]? excludedUCIMoveString, int depth = DefaultSearchDepth)
    {
        var seachResult = SearchBestMove(fen, depth);
        var bestMoveFound = seachResult.BestMove;

        if (allowedUCIMoveString is not null)
        {
            Assert.Contains(bestMoveFound.UCIString(), allowedUCIMoveString);
        }

        if (excludedUCIMoveString is not null)
        {
            Assert.False(excludedUCIMoveString.Contains(bestMoveFound.UCIString()));
        }

        return seachResult;
    }

    protected static SearchResult SearchBestMove(string fen, int depth = DefaultSearchDepth)
    {
        var engine = GetEngine(fen);
        return engine.BestMove(new($"go depth {depth}"));
    }

    protected static Engine GetEngine(string fen)
    {
        var engine = GetEngine();

        return SetEnginePosition(engine, fen);
    }

    protected static Engine GetEngine(string fen, in TranspositionTable tt)
    {
        var engine = GetEngine(in tt);

        return SetEnginePosition(engine, fen);
    }

    protected static Engine GetEngine()
    {
        var mock = new Mock<ChannelWriter<object>>();

        mock
            .Setup(m => m.WriteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        return GetEngine(mock.Object);
    }

    protected static Engine GetEngine(ChannelWriter<object> engineWriter)
    {
        var tt = new TranspositionTable();
        _transpositionTables.GetOrAdd(TestContext.CurrentContext.Test.ID, _ => []).Add(tt);

        tt.Clear();

        return new Engine(0, engineWriter, in tt);
    }

    protected static Engine GetEngine(in TranspositionTable tt)
    {
        var mock = new Mock<ChannelWriter<object>>();

        mock
            .Setup(m => m.WriteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        return new Engine(-1, mock.Object, in tt);
    }

    protected static Engine SetEnginePosition(Engine engine, string fen)
    {
        engine.SetGame(new Game(fen));

        return engine;
    }
}
