using Lynx.Model;
using Lynx.UCI.Commands.GUI;
using NLog;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace Lynx;

public sealed partial class Engine : IDisposable
{
    internal const int DefaultMaxDepth = 5;

    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private readonly int _id;
    private readonly ChannelWriter<object> _engineWriter;
    private readonly TranspositionTable _tt;
    private SearchConstraints _searchConstraints;

    private bool _disposedValue;

    private bool _isSearching;

    public double AverageDepth { get; private set; }

#pragma warning disable IDISP008 // Don't assign member with injected and created disposables - caused by SetGame, internal-only for tests
    public Game Game { get; private set; }
#pragma warning restore IDISP008 // Don't assign member with injected and created disposables

    public bool PendingConfirmation { get; set; }

    private bool IsMainEngine => _id == Searcher.MainEngineId;

#pragma warning disable EPS09 // Pass an argument for an 'in' parameter explicitly
    public Engine(ChannelWriter<object> engineWriter) : this(0, engineWriter, new()) { }
#pragma warning restore EPS09 // Pass an argument for an 'in' parameter explicitly

#pragma warning disable RCS1163 // Unused parameter - used in Release mode
    public Engine(int id, ChannelWriter<object> engineWriter, in TranspositionTable tt)
#pragma warning restore RCS1163 // Unused parameter
    {
        _id = id;
        _engineWriter = engineWriter;
        _tt = tt;

        AverageDepth = 0;
        Game = new Game(Constants.InitialPositionFEN);

        // Update ResetEngine() after any changes here
        _moveNodeCount = new ulong[12][];
        for (int i = 0; i < _moveNodeCount.Length; ++i)
        {
            _moveNodeCount[i] = new ulong[64];
        }

        AdviseHugePagesForSearchTables();

        _logger.Debug("Engine {0} initialized", _id);
    }

    /// <summary>
    /// The search tables are pinned arrays (they never move) allocated one after another, so they usually share a contiguous block of about 5.7 MB.
    /// Advising that block, rounded out to whole 2 MB pages, puts it on huge pages without changing how the tables are allocated or accessed.
    /// Update it after adding or removing pinned tables
    /// </summary>
    private unsafe void AdviseHugePagesForSearchTables()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

#pragma warning disable SCA1020 // Do not use a member of an unmarked generic with a non-copyable type - Unsafe.AsPointer doesn't read the value
        ReadOnlySpan<(nuint Address, nuint Bytes)> tables =
        [
            Block(in _pVTable),
            Block(in _killerMoves),
            Block(in _counterMoves),
            Block(in _pieceToQuietHistory),
            Block(in _butterflyQuietHistory),
            Block(in _captureHistory),
            Block(in _continuationHistory),
            Block(in _pawnCorrHistory),
            Block(in _nonPawnCorrHistory),
            Block(in _minorCorrHistory),
            Block(in _majorCorrHistory),
            Block(in _materialCorrHistory),
            Block(in _continuationCorrHistory),
            Block(in _maxDepthReached),
            ((nuint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_pawnEvalTable)), (nuint)_pawnEvalTable.Length * (nuint)sizeof(PawnTableElement)),
        ];
#pragma warning restore SCA1020 // Do not use a member of an unmarked generic with a non-copyable type

        nuint start = nuint.MaxValue;
        nuint end = 0;
        nuint totalBytes = 0;

        foreach (var (address, bytes) in tables)
        {
            start = Math.Min(start, address);
            end = Math.Max(end, address + bytes);

            totalBytes += bytes;
        }

        // Tables interleaved, which can happen if engines are created simultaneously
        if (end - start > 2 * totalBytes)
        {
            _logger.Info("Engine {0}: search tables aren't contiguous ({1} bytes apart for {2} bytes of tables), skipping huge pages", _id, end - start, totalBytes);
            return;
        }

        HugePages.AdviseAndCollapseHugePages(start, end);

        static (nuint Address, nuint Bytes) Block<T>(in PinnedArray<T> table)
            where T : unmanaged
        {
            return ((nuint)table.Pointer, (nuint)table.Length * (nuint)sizeof(T));
        }
    }

    public void Warmup()
    {
        AdjustPosition(Configuration.EngineSettings.IsChess960 ? Constants.SuperLongPositionCommand_DFRC : Constants.SuperLongPositionCommand);

        const string goWarmupCommand = "go depth 10";
        var command = new GoCommand(goWarmupCommand);

        BestMove(command);

        Bench(Configuration.EngineSettings.WarmupBenchDepth);
    }

    private void ResetEngine()
    {
        // Clear histories
        for (int i = 0; i < 12; ++i)
        {
            Array.Clear(_moveNodeCount[i]);
        }

        _pieceToQuietHistory.Clear();
        _butterflyQuietHistory.Clear();
        _captureHistory.Clear();
        _continuationHistory.Clear();
        _counterMoves.Clear();

        Array.Clear(_pawnEvalTable);

        _pawnCorrHistory.Clear();
        _nonPawnCorrHistory.Clear();
        _minorCorrHistory.Clear();
        _majorCorrHistory.Clear();
        _materialCorrHistory.Clear();
        _continuationCorrHistory.Clear();

        // No need to clear killer move or pv table because they're cleared on every search (IDDFS)
    }

    [Obsolete("Test only")]
    internal void SetGame(Game game)
    {
        Game.Dispose();
        Game = game;
    }

    public void NewGame()
    {
        AverageDepth = 0;
        Game.ParseFEN(Constants.InitialPositionFEN);

        ResetEngine();
    }

    public void AdjustPosition(ReadOnlySpan<char> rawPositionCommand)
    {
        Game.ParsePositionCommand(rawPositionCommand);
    }

    /// <summary>
    /// Extracts the actual legal moves to search among <see cref="GoCommand.SearchMoves"/> for the current position.
    /// </summary>
    public Move[] GetSearchMoves(GoCommand goCommand)
    {
        if (goCommand.SearchMoves.Length == 0)
        {
            return [];
        }

        Span<Move> pseudoLegalMoves = stackalloc Move[Constants.MaxNumberOfPseudolegalMovesInAPosition];
        pseudoLegalMoves = MoveGenerator.GenerateAllMoves(Game.CurrentPosition, pseudoLegalMoves);

        var searchMoves = new HashSet<Move>(goCommand.SearchMoves.Length);

        foreach (var rawMove in goCommand.SearchMoves)
        {
            if (!MoveExtensions.TryParseFromUCIString(rawMove, pseudoLegalMoves, out var parsedMove))
            {
                _logger.Warn("searchmoves move {Move} is not a pseudolegal move for position {Position}, ignoring it", rawMove, Game.FEN);
                continue;
            }

            var move = parsedMove.Value;
            var gameState = Game.CurrentPosition.MakeMove(move);
            var isLegal = Game.CurrentPosition.WasProduceByAValidMove();
            Game.CurrentPosition.UnmakeMove(move, gameState);

            if (!isLegal)
            {
                _logger.Warn("searchmoves move {Move} is not a legal move for position {Position}", rawMove, Game.FEN);
                continue;
            }

            searchMoves.Add(move);
        }

        if (searchMoves.Count == 0)
        {
            _logger.Warn("searchmoves {Moves} doesn't contain any legal moves for position {Position}, performing a full search instead", string.Join(", ", goCommand.SearchMoves), Game.FEN);

            return [];
        }

        return [.. searchMoves];
    }

    /// <summary>
    /// Uses <see cref="TimeManager.CalculateTimeManagement(Game, GoCommand, Move[])"/> internally
    /// </summary>
    public SearchResult BestMove(GoCommand goCommand)
    {
        var searchConstraints = TimeManager.CalculateTimeManagement(Game, goCommand, GetSearchMoves(goCommand));

        return BestMove(in searchConstraints, isPondering: false, CancellationToken.None, CancellationToken.None);
    }

    public SearchResult BestMove(in SearchConstraints searchConstrains, bool isPondering, CancellationToken absoluteSearchCancellationToken, CancellationToken searchCancellationToken)
    {
        _searchConstraints = searchConstrains;

        using var jointCts = CancellationTokenSource.CreateLinkedTokenSource(absoluteSearchCancellationToken, searchCancellationToken);

        SearchResult resultToReturn = IDDFS(isPondering, jointCts.Token);
        //SearchResult resultToReturn = await SearchBestMove(maxDepth, decisionTime);

        Game.ResetCurrentPositionToBeforeSearchState();
        if (!isPondering
            && resultToReturn.BestMove != default
            && !absoluteSearchCancellationToken.IsCancellationRequested)    // Extra engines position never gets updated, but even if we tried to do it here, we can never guarantee to update it with the overall chosen move
        {
            Game.MakeMove(resultToReturn.BestMove);
            Game.UpdateInitialPosition();
        }

        AverageDepth += (resultToReturn.Depth - AverageDepth) / Math.Ceiling(0.5 * Game.PositionHashHistoryLength());

        return resultToReturn;
    }

#pragma warning disable S1144 // Unused private types or members should be removed - wanna keep this around
    private async ValueTask<SearchResult> SearchBestMove(bool isPondering, CancellationToken absoluteSearchCancellationToken, CancellationToken searchCancellationToken)
#pragma warning restore S1144 // Unused private types or members should be removed
    {
        using var jointCts = CancellationTokenSource.CreateLinkedTokenSource(absoluteSearchCancellationToken, searchCancellationToken);

        if (!Configuration.EngineSettings.UseOnlineTablebaseInRootPositions || Game.CurrentPosition.CountPieces() > Configuration.EngineSettings.OnlineTablebaseMaxSupportedPieces)
        {
            return IDDFS(isPondering, jointCts.Token);
        }

        // Local copy of positionHashHistory and HalfMovesWithoutCaptureOrPawnMove so that it doesn't interfere with regular search
        var currentHalfMovesWithoutCaptureOrPawnMove = Game.HalfMovesWithoutCaptureOrPawnMove;

        var cancellationToken = jointCts.Token;
#pragma warning disable MA0040, S8949 // Forward the CancellationToken parameter to methods that take one
        var tasks = new Task<SearchResult?>[] {
                // Other copies of positionHashHistory and HalfMovesWithoutCaptureOrPawnMove (same reason)
                ProbeOnlineTablebase(Game.CurrentPosition, Game.CopyPositionHashHistory(),  Game.HalfMovesWithoutCaptureOrPawnMove, cancellationToken),
                Task.Run(()=>(SearchResult?)IDDFS(isPondering, cancellationToken)),
            };
#pragma warning restore MA0040, S8949 // Forward the CancellationToken parameter to methods that take one

        var resultList = await Task.WhenAll(tasks);
        var searchResult = resultList[1];
        var tbResult = resultList[0];

        if (searchResult is not null)
        {
            _logger.Info("Search evaluation result - score: {0}, mate: {1}, depth: {2}, pv: {3}",
                searchResult.Score, searchResult.Mate, searchResult.Depth, string.Join(", ", searchResult.Moves.Select(m => m.UCIString())));
        }

        if (tbResult is not null)
        {
            _logger.Info("Online tb probing result - mate: {0}, moves: {1}",
                tbResult.Mate, string.Join(", ", tbResult.Moves.Select(m => m.UCIString())));

            if (searchResult?.Mate > 0 && searchResult.Mate <= tbResult.Mate && searchResult.Mate + currentHalfMovesWithoutCaptureOrPawnMove < 96)
            {
                _logger.Info("Relying on search result mate line due to dtm match and low enough dtz");
                ++searchResult.Depth;
                tbResult = null;
            }
        }

        return tbResult ?? searchResult!;
    }

    public SearchResult? Search(in SearchConstraints searchConstraints, bool isPondering, CancellationToken absoluteSearchCancellationToken, CancellationToken searchCancellationToken)
    {
#if MULTITHREAD_DEBUG
        _logger.Debug("[#{EngineId}] Starting search using thread {ThreadId}", _id, Environment.CurrentManagedThreadId);
#endif

        if (_isSearching)
        {
            _logger.Warn("Search already in progress");
        }
        _isSearching = true;

        Thread.CurrentThread.Priority = ThreadPriority.Highest;

        try
        {
            return BestMove(in searchConstraints, isPondering, absoluteSearchCancellationToken, searchCancellationToken);
        }
        catch (Exception e)
        {
            _logger.Fatal(e, "[#{EngineId}] Error in {Method} for position {Position}", _id, nameof(Search), Game.FEN);
            return null;
        }
        finally
        {
            _isSearching = false;
        }
    }

    private void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                Game.Dispose();
            }
            _disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);

#pragma warning disable S3234, IDISP024 // "GC.SuppressFinalize" should not be invoked for types without destructors - https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/implementing-dispose
        GC.SuppressFinalize(this);
#pragma warning restore S3234, IDISP024 // "GC.SuppressFinalize" should not be invoked for types without destructors
    }
}
