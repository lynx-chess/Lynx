using Lynx.Model;
using Lynx.UCI.Commands.Engine;
using Lynx.UCI.Commands.GUI;
using NLog;
using System.Diagnostics;
using System.Threading.Channels;

namespace Lynx;

public sealed class Searcher : IDisposable
{
    private readonly ChannelReader<string> _uciReader;
    private readonly ChannelWriter<object> _engineWriter;
    private readonly Logger _logger;

    internal const int MainEngineId = 1;

    #region UCI go command state

    /// <summary>
    /// This guards go command state (<see cref="_pendingGoCommands"/>, <see cref="_isProcessingGoCommand"/>, <see cref="_stopRequestedForPendingGo"/>, <see cref="_isPondering"/>, <see cref="_isPonderHit"/>, <see cref="_isInfinite"/> and <see cref="_isEndOfInput"/>)
    private readonly Lock _goCommandStateLock = new();

    /// <summary>
    /// go commands received by the listener but not yet processed by the searcher
    /// </summary>
    private int _pendingGoCommands;

    private bool _isProcessingGoCommand;
    private bool _stopRequestedForPendingGo;


    private bool _isPondering;
    private bool _isPonderHit;
    private bool _isInfinite;
    private bool _isEndOfInput;

    #endregion

    private int _searchThreadsCount;
    private Engine _mainEngine;
    private SearchWorker[] _extraWorkers = [];
    private TranspositionTable _tt;

    private CancellationTokenSource _searchCancellationTokenSource;
    private CancellationTokenSource _absoluteSearchCancellationTokenSource;

    public Position CurrentPosition => _mainEngine.Game.CurrentPosition;

    public string FEN => _mainEngine.Game.FEN;

    private bool _firstRun;
    private bool _disposedValue;

    private static bool _pendingTablesRebuild;

    public Searcher(ChannelReader<string> uciReader, ChannelWriter<object> engineWriter)
    {
        InitializeStaticClasses();

        _firstRun = true;
        _uciReader = uciReader;
        _engineWriter = engineWriter;

        _tt = new();
        _mainEngine = new Engine(MainEngineId, _engineWriter, in _tt);
        _absoluteSearchCancellationTokenSource = new();
        _searchCancellationTokenSource = new();

        _searchThreadsCount = Configuration.EngineSettings.Threads;

        _logger = LogManager.GetCurrentClassLogger();
        _logger.Info("Threads:\t{0}", _searchThreadsCount);

        AllocateExtraEngines();

#if !DEBUG
        if (!Configuration.EngineSettings.SkipWarmup)
        {
            Warmup();
        }
#endif
        _tt.Clear();

        ForceGCCollection();
    }

    public async Task Run(CancellationToken cancellationToken)
    {
        try
        {
            while (await _uciReader.WaitToReadAsync(cancellationToken) && !cancellationToken.IsCancellationRequested)
            {
                if (_uciReader.TryRead(out var rawCommand))
                {
                    try
                    {
                        var goCommand = new GoCommand(rawCommand);

                        BeginGoCommand(Configuration.EngineSettings.IsPonder && goCommand.Ponder, goCommand.Infinite);

                        await OnGoCommand(goCommand);
                    }
                    catch (Exception e)
                    {
                        _logger.Error(e, "Error processing UCI go command");
                    }
                    finally
                    {
                        EndGoCommand();
                    }
                }
            }
        }
        catch (Exception e)
        {
            _logger.Fatal(e, "Error in search thread");
        }
        finally
        {
            _logger.Info("Finishing {0}", nameof(Searcher));
        }
    }

    public void PrintCurrentPosition() => _mainEngine.Game.CurrentPosition.Print(_mainEngine.Game.HalfMovesWithoutCaptureOrPawnMove, _mainEngine.Game.FullMoves);

    private void BeginGoCommand(bool isPondering, bool isInfinite)
    {
        // We lock the state to make sure not we don't process stop commands between go command being registed and its full processing here
        lock (_goCommandStateLock)
        {
            _isProcessingGoCommand = true;

            if (_pendingGoCommands > 0)
            {
                --_pendingGoCommands;
            }

#pragma warning disable S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods
            if (!_absoluteSearchCancellationTokenSource.TryReset())
            {
                _absoluteSearchCancellationTokenSource.Dispose();
                _absoluteSearchCancellationTokenSource = new();
            }

            if (!_searchCancellationTokenSource.TryReset())
            {
                _searchCancellationTokenSource.Dispose();
                _searchCancellationTokenSource = new();
            }
#pragma warning restore S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods

            _isPondering = isPondering;
            _isInfinite = isInfinite;

            if (!isPondering)
            {
                // We ignore any previous ponderhits if the go command doesn't include ponder
                _isPonderHit = false;
            }
            else if (_isPonderHit)
            {
                // If ponderhit is received right before this 'go ponder', there's no point in searching
                _absoluteSearchCancellationTokenSource.Cancel();
            }

            // Only true if _pendingGoCommands > 0 while processing the stop command
            // This happens when GUi starts a go ponder search, followed by a stop + regular go:
            // stop command is processed after the go ponder is registered, but the go ponder is processed afterwrads
            if (_stopRequestedForPendingGo)
            {
                _stopRequestedForPendingGo = false;

                // The search returns right away, with a 'bestmove' as every 'go' requires
                _absoluteSearchCancellationTokenSource.Cancel();
            }

            // Input is over, we either stop a go infinite/go ponder search or it'll run indefinitely
            if (_isEndOfInput && (isPondering || isInfinite))
            {
                _absoluteSearchCancellationTokenSource.Cancel();
            }
        }
    }

    private void EndGoCommand()
    {
        lock (_goCommandStateLock)
        {
            _isProcessingGoCommand = false;

            // Not necessarily consumed already if the search threw
            _isPondering = false;
            _isPonderHit = false;
            _isInfinite = false;
        }
    }

    /// <summary>
    /// Meant to be invoked only by the listener thread
    /// </summary>
    public void WaitForSearchesAtEndOfInput()
    {
        lock (_goCommandStateLock)
        {
            _isEndOfInput = true;

            // Input is over, we either stop a go infinite/go ponder search or it'll run indefinitely
            if (_isProcessingGoCommand && (_isPondering || _isInfinite))
            {
                _absoluteSearchCancellationTokenSource.Cancel();
            }
        }

        while (true)
        {
            lock (_goCommandStateLock)
            {
                if (_pendingGoCommands == 0 && !_isProcessingGoCommand)
                {
                    return;
                }
            }

            // Blocking the listener thread is acceptable, since no more input will come
            Thread.Sleep(10);
        }
    }

    private async Task OnGoCommand(GoCommand goCommand)
    {
        _firstRun = false;

        // Originally before the search (instead of after) to prevent empty entries from competing in age vs depth 0 ones, altough that reason no longer applies
        _tt.BumpAge();

        if (_searchThreadsCount == 1)
        {
            SingleThreadedSearch(goCommand);
        }
        else
        {
            await MultiThreadedSearch(goCommand);
        }
    }

    /// <summary>
    /// Even if a pondering search finishes early (i.e. mate detected, max depth reached),
    /// engines aren't expected to send search results to the GUI until a stop or ponderhit is sent to them
    /// For those cases, this method waits until <see cref="_absoluteSearchCancellationTokenSource"/> is cancelled by stop or ponderhit.
    /// </summary>
    /// <returns><see langword="true"/> for ponderhit, <see langword="false"/> for stop</returns>
    private bool WaitForPonderHitOrStop()
    {
        _absoluteSearchCancellationTokenSource.Token.WaitHandle.WaitOne();

        lock (_goCommandStateLock)
        {
            var isPonderHit = _isPonderHit;

            _isPonderHit = false;
            _isPondering = false;

            return isPonderHit;
        }
    }

    private bool IsPonderHitRequested()
    {
        lock (_goCommandStateLock)
        {
            return _isPonderHit;
        }
    }

    private void SingleThreadedSearch(GoCommand goCommand)
    {
        var searchConstraints = TimeManager.CalculateTimeManagement(_mainEngine.Game, goCommand, _mainEngine.GetSearchMoves(goCommand));
        var isPondering = Configuration.EngineSettings.IsPonder && goCommand.Ponder;

        if (!isPondering)
        {
            if (searchConstraints.HardLimitTimeBound != SearchConstraints.DefaultHardLimitTimeBound)
            {
                _searchCancellationTokenSource.CancelAfter(searchConstraints.HardLimitTimeBound);
            }

            var searchResult = _mainEngine.Search(in searchConstraints, isPondering: false, _absoluteSearchCancellationTokenSource.Token, _searchCancellationTokenSource.Token);

            if (searchResult is not null)
            {
                // Final info command
                _engineWriter.TryWrite(searchResult);

                // bestmove command
                _engineWriter.TryWrite(new BestMoveCommand(searchResult));
            }
        }
        else
        {
            // Pondering
            _logger.Debug("Pondering");

            SearchResult? searchResult = null;

            // Avoid searching if early ponderhit
            if (!IsPonderHitRequested())
            {
                searchResult = _mainEngine.Search(in searchConstraints, isPondering: true, _absoluteSearchCancellationTokenSource.Token, CancellationToken.None);

                if (searchResult is not null)
                {
                    // Final info command
                    _engineWriter.TryWrite(searchResult);

                    // We don't print bestmove command when ponder + ponderhit though
                }
            }

            // Avoiding the scenario where search finishes early (i.e. mate detected, max depth reached) and results comes
            // before a potential ponderhit command
            if (WaitForPonderHitOrStop())
            {
                // PonderHit cancelled the token from _absoluteSearchCancellationTokenSource
#pragma warning disable S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods
                _absoluteSearchCancellationTokenSource.Dispose();
#pragma warning restore S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods
                _absoluteSearchCancellationTokenSource = new();

                if (searchResult is null
                    || searchResult.Depth < Configuration.EngineSettings.PonderHitMinDepthToStopSearch
                    || searchConstraints.HardLimitTimeBound >= Configuration.EngineSettings.PonderHitMinTimeToContinueSearch)
                {
                    _logger.Debug("Ponder hit - restarting search now with time constraints");

                    if (searchConstraints.HardLimitTimeBound != SearchConstraints.DefaultHardLimitTimeBound)
                    {
                        _searchCancellationTokenSource.CancelAfter(searchConstraints.HardLimitTimeBound);
                    }

                    searchResult = _mainEngine.Search(in searchConstraints, isPondering: false, _absoluteSearchCancellationTokenSource.Token, _searchCancellationTokenSource.Token);
                }
                else
                {
                    _logger.Info("Ponder hit - settling for initial pondering search result due to low hard limit: " +
                        "{HardLimitTimeBound}ms (< {MinTime}ms), depth: {Depth} (>= {MaxDepth})",
                        searchConstraints.HardLimitTimeBound, Configuration.EngineSettings.PonderHitMinTimeToContinueSearch, searchResult.Depth, Configuration.EngineSettings.PonderHitMinDepthToStopSearch);
                }

                if (searchResult is not null)
                {
                    // Final info command
                    _engineWriter.TryWrite(searchResult);
                }
            }

            if (searchResult is not null)
            {
                // We print best move even in case of go ponder + stop, in which case IDEs are expected to ignore it
                _engineWriter.TryWrite(new BestMoveCommand(searchResult));
            }
        }
    }

    private async Task MultiThreadedSearch(GoCommand goCommand)
    {
        // Basic lazy SMP implementation
        // Extra engines run in "go infinite" mode and their purpose is to populate the TT
        // Not UCI output is produced by them nor their search results are taken into account
        var searchMoves = _mainEngine.GetSearchMoves(goCommand);

        var extraEnginesSearchConstraints = SearchConstraints.Infinite(searchMoves);

        var searchConstraints = TimeManager.CalculateTimeManagement(_mainEngine.Game, goCommand, searchMoves);
        var isPondering = Configuration.EngineSettings.IsPonder && goCommand.Ponder;

        if (!isPondering)
        {
            await MultithreadedSearch(searchConstraints, extraEnginesSearchConstraints);
        }
        else
        {
#if MULTITHREAD_DEBUG
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var lastElapsed = sw.ElapsedMilliseconds;
#endif

            // Pondering
            _logger.Debug("Pondering");

            SearchResult? finalSearchResult = null;

            // Avoid searching if early ponderhit
            if (!IsPonderHitRequested())
            {
                finalSearchResult = await MultithreadedSearch(searchConstraints, extraEnginesSearchConstraints, isPondering: true);
            }

            // Avoiding the scenario where search finishes early (i.e. mate detected, max depth reached) and results comes
            // before a potential ponderhit command
            if (WaitForPonderHitOrStop())
            {
                // PonderHit cancelled the token from _absoluteSearchCancellationTokenSource
#pragma warning disable S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods
                _absoluteSearchCancellationTokenSource.Dispose();
#pragma warning restore S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods
                _absoluteSearchCancellationTokenSource = new();

                if (finalSearchResult is null
                    || finalSearchResult.Depth < Configuration.EngineSettings.PonderHitMinDepthToStopSearch
                    || searchConstraints.HardLimitTimeBound >= Configuration.EngineSettings.PonderHitMinTimeToContinueSearch)
                {
                    _logger.Debug("Ponder hit - restarting search now with time constraints");

                    if (searchConstraints.HardLimitTimeBound != SearchConstraints.DefaultHardLimitTimeBound)
                    {
                        _searchCancellationTokenSource.CancelAfter(searchConstraints.HardLimitTimeBound);
                    }

                    finalSearchResult = await MultithreadedSearch(searchConstraints, extraEnginesSearchConstraints);
                }
                else
                {
                    _logger.Info("Ponder hit - settling for initial pondering search result due to low hard limit: " +
                        "{HardLimitTimeBound}ms (< {MinTime}ms), depth: {Depth} (>= {MaxDepth})",
                        searchConstraints.HardLimitTimeBound, Configuration.EngineSettings.PonderHitMinTimeToContinueSearch, finalSearchResult.Depth, Configuration.EngineSettings.PonderHitMinDepthToStopSearch);

                    // Final info command
                    _engineWriter.TryWrite(finalSearchResult);

                    // bestmove command
                    _engineWriter.TryWrite(new BestMoveCommand(finalSearchResult));
                }
            }
            else // stop
            {
                if (finalSearchResult is not null)
                {
                    // We print best move even in case of go ponder + stop, in which case IDEs are expected to ignore it
                    _engineWriter.TryWrite(new BestMoveCommand(finalSearchResult));
                }
            }
        }
    }

    private async Task<SearchResult?> MultithreadedSearch(SearchConstraints searchConstraints, SearchConstraints extraEnginesSearchConstraints, bool isPondering = false)
    {
#if MULTITHREAD_DEBUG
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var lastElapsed = sw.ElapsedMilliseconds;
#endif

        if (!isPondering && searchConstraints.HardLimitTimeBound != SearchConstraints.DefaultHardLimitTimeBound)
        {
            _searchCancellationTokenSource.CancelAfter(searchConstraints.HardLimitTimeBound);
        }

        SearchResult? finalSearchResult = null;

        // This linked one is cancelled either by the main search finishing on its own, or by 'stop'/'ponderhit'.
        using var extraEnginesCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(_absoluteSearchCancellationTokenSource.Token);

#pragma warning disable IDISP013 // Await in using - we aren't returning the task
        var tasks = _extraWorkers
            .Select(worker => worker.Search(in extraEnginesSearchConstraints, isPondering, extraEnginesCancellationTokenSource.Token, CancellationToken.None))
            .ToArray();
#pragma warning restore IDISP013 // Await in using

#if MULTITHREAD_DEBUG
        _logger.Info("[MT] End of extra searches prep, {0} ms", sw.ElapsedMilliseconds - lastElapsed);
        lastElapsed = sw.ElapsedMilliseconds;
#endif

        finalSearchResult = _mainEngine.Search(in searchConstraints, isPondering, _absoluteSearchCancellationTokenSource.Token, _searchCancellationTokenSource.Token);

#if MULTITHREAD_DEBUG
        _logger.Info("[MT] End of main search, {0} ms", sw.ElapsedMilliseconds - lastElapsed);
        lastElapsed = sw.ElapsedMilliseconds;
#endif

        // Even while pondering, main search can finish on its own (i.e. mate detected, max depth reached)
        // Doing _absoluteSearchCancellationTokenSource.CancelAsync() here while pondering could look like a UCI stop or ponderhit
        await extraEnginesCancellationTokenSource.CancelAsync();

#if MULTITHREAD_DEBUG
        _logger.Info("[MT] End of extra searches, {0} ms", sw.ElapsedMilliseconds - lastElapsed);
        lastElapsed = sw.ElapsedMilliseconds;
#endif

        var totalNodes = finalSearchResult?.Nodes ?? 0;
        var finalTime = finalSearchResult?.Time ?? 0;

#pragma warning disable MA0079, S9426 // Forward the CancellationToken using .WithCancellation()
        await foreach (var task in Task.WhenEach(tasks))
        {
            var extraResult = await task;

            if (extraResult is not null)
            {
                totalNodes += extraResult.Nodes;

                if (finalSearchResult is null)
                {
                    finalSearchResult = extraResult;
                    finalTime = extraResult.Time;
                    continue;
                }

                // Thread voting, original impl slightly corrected based on by Heimdall's (based on Berserk's)
                // Skipped when MultiPV > 1, since only the first line is considered in the current implementation
                if (extraResult.BestMove != default && Configuration.EngineSettings.MultiPV == 1)
                {
#if MULTITHREAD_DEBUG
                    var previousEngineId = finalSearchResult.EngineId;
                    var previousDepth = finalSearchResult.Depth;
                    var previousScore = finalSearchResult.Score;
                    var previousMate = finalSearchResult.Mate;
                    var previousBestMove = finalSearchResult.BestMove;
#endif

                    finalSearchResult = finalSearchResult.Mate switch
                    {
                        0                                                                                   // No mate detected in main thread:
                            when                                                                            //      Extra thread:
                                extraResult.Mate > 0                                                        //          Mate
                                    || extraResult.Depth > finalSearchResult.Depth                          //          ||  Higher depth
                                    || (extraResult.Depth == finalSearchResult.Depth                        //          ||  Same depth, better score
                                        && extraResult.Score > finalSearchResult.Score)

                                => extraResult,
                        > 0                                                                                 // Mating in main thread:
                            when                                                                            //      Extra thread:
                                extraResult.Mate > 0                                                        //          Still mating
                                    && (extraResult.Mate < finalSearchResult.Mate                           //          &&  [But faster (shorter mate)
                                        || (extraResult.Mate == finalSearchResult.Mate                      //              || Same mating distance, but higher depth]
                                            && extraResult.Depth > finalSearchResult.Depth))

                                => extraResult,

                        < 0                                                                                 // Mated in main thread:
                            when                                                                            //      Extra thread:
                                extraResult.Mate > 0                                                        //          We're mating instead (which shouldn't happen, but ¯\_(ツ)_/¯ )
                                    || (extraResult.Mate < 0                                                //              || Still mated (to avoid replacing a known mate with the result of a thread that hasn't detected the mate yet)
                                        && extraResult.Mate >= -Configuration.EngineSettings.MaxDepth / 2   //                  && Realistic mated score
                                        && (extraResult.Depth > finalSearchResult.Depth                     //                  && Higher depth
                                            || (extraResult.Depth == finalSearchResult.Depth                //                      || Same depth
                                                && extraResult.Mate < finalSearchResult.Mate                //                          && Still mated, but longer mate
                                                && extraResult.BestMove != finalSearchResult.BestMove)))    //                          && which is only possible if the best move is not the same (otherwise the shorter mate score is more accurate)

                                => extraResult,

                        _ => finalSearchResult,
                    };

#if MULTITHREAD_DEBUG
                    if (previousEngineId != finalSearchResult.EngineId)
                    {
                        if (_logger.IsInfoEnabled)
                        {
                            if (previousBestMove != finalSearchResult.BestMove)
                            {
                                _logger.Info("[MT] Thread voting: #{EngineId1} ({BestMove1}, Depth {Depth1}, cp {Score1}, mate {Mate1}) -> #{EngineId2} ({BestMove2}, (Depth {Depth2}, cp {Score2}, mate {Mate2}) | {FEN}",
                                    previousEngineId, previousBestMove.UCIStringMemoized(), previousDepth, previousScore, previousMate.ToString(Constants.NumberWithSignFormat),
                                    finalSearchResult.EngineId, finalSearchResult.BestMove.UCIStringMemoized(), finalSearchResult.Depth, finalSearchResult.Score, finalSearchResult.Mate.ToString(Constants.NumberWithSignFormat),
                                    _mainEngine.Game.PositionBeforeLastSearch.FEN(_mainEngine.Game.HalfMovesWithoutCaptureOrPawnMove));
                            }
                        }
                        else if (_logger.IsDebugEnabled)
                        {
                            _logger.Debug("[MT] Thread voting: #{EngineId1} ({BestMove1}, Depth {Depth1}, cp {Score1}, mate {Mate1}) -> #{EngineId2} ({BestMove2}, (Depth {Depth2}, cp {Score2}, mate {Mate2}) | {FEN}",
                                previousEngineId, previousBestMove.UCIStringMemoized(), previousDepth, previousScore, previousMate.ToString(Constants.NumberWithSignFormat),
                                finalSearchResult.EngineId, finalSearchResult.BestMove.UCIStringMemoized(), finalSearchResult.Depth, finalSearchResult.Score, finalSearchResult.Mate.ToString(Constants.NumberWithSignFormat),
                                _mainEngine.Game.PositionBeforeLastSearch.FEN(_mainEngine.Game.HalfMovesWithoutCaptureOrPawnMove));
                        }
                    }
#endif
                }
            }
        }
#pragma warning restore MA0079, S9426 // Forward the CancellationToken using .WithCancellation()

        if (finalSearchResult is not null)
        {
            finalSearchResult.Nodes = totalNodes;
            finalSearchResult.Time = finalTime;

            finalSearchResult.NodesPerSecond = Utils.CalculateNps(finalSearchResult.Nodes, 0.001 * finalSearchResult.Time);

#if MULTITHREAD_DEBUG
            _logger.Info("[MT] End of multithread calculations, {0} ms", sw.ElapsedMilliseconds - lastElapsed);
#endif

            // Final info command
            _engineWriter.TryWrite(finalSearchResult);

            if (!isPondering)
            {
                // bestmove command
                _engineWriter.TryWrite(new BestMoveCommand(finalSearchResult));
            }
        }

        return finalSearchResult;
    }

    public void AdjustPosition(ReadOnlySpan<char> command)
    {
        // Can't update _mainEngine.Game until previous search is completed
        // Most GUIs wait until a bestmove is sent before sending a new position + go command (cutechess, fastchess), but some others might not
        // Also waiting for go commands that haven't been picked up by the search thread yet, otherwise the position could change before their search starts.
        WaitForGoCommandsToFinish();

        _mainEngine.AdjustPosition(command);

        foreach (var worker in _extraWorkers)
        {
            worker.Engine.AdjustPosition(command);
        }
    }

    /// <summary>
    /// Blocks until there's no go command being processed by the search thread, nor waiting to be picked up by it.
    /// Meant to be invoked only by the listener thread
    /// </summary>
    private void WaitForGoCommandsToFinish()
    {
        SpinWait.SpinUntil(() =>
        {
            lock (_goCommandStateLock)
            {
                return _pendingGoCommands == 0 && !_isProcessingGoCommand;
            }
        });
    }

    /// <summary>
    /// To be invoked by the UCI listener thread as soon as a go command is received, before enqueuing it
    /// </summary>
    public void RegisterPendingGoCommand()
    {
        lock (_goCommandStateLock)
        {
            ++_pendingGoCommands;
        }
    }

    public void StopSearching()
    {
        lock (_goCommandStateLock)
        {
            // Early stop command: the previous go command was received but not yet processed in the searcher thread
            if (_pendingGoCommands > 0)
            {
                _stopRequestedForPendingGo = true;
            }

            _absoluteSearchCancellationTokenSource.Cancel();
        }
    }

    public void PonderHit()
    {
        lock (_goCommandStateLock)
        {
            // Pending go commands handled in BeginGoCommand
            if (!_isPondering && _pendingGoCommands == 0)
            {
                _logger.Warn("Unexpected ponderhit: no pondering search in progress. Ignoring it");
                return;
            }

            _isPonderHit = true;
            _absoluteSearchCancellationTokenSource.Cancel();
        }
    }

    public void NewGame()
    {
        // ucinewgame isn't supposed to arrive in the middle of a search, but hey ¯\_(ツ)_/¯
        // Stopping the search prevents the engine from crashing in that situation
        StopSearching();
        WaitForGoCommandsToFinish();

        var sw = Stopwatch.StartNew();

        var averageDepth = _mainEngine.AverageDepth;
        if (averageDepth > 0 && averageDepth < int.MaxValue)
        {
            _logger.Info("Average depth: {0}", averageDepth);
        }

        // Static tables rebuild: if any search parameter changed, static tables put together on startup need to be rebuilt
        RebuildStaticTables();

        // Threads update - before hash update to take advantage of multithreaded TT initialization (clearing)
        // if .Clear() is ever moved to TranspositionTable constructor.
        var threadsUpdated = UpdateThreads();
        if (threadsUpdated)
        {
            _logger.Warn("Unexpected Threads update - should have happened on 'setoption'");
        }

        // Hash update - after hash update to potentially take advantage of multithreaded TT
        // initialization (clearing/zeroing), if .Clear() is ever moved to TranspositionTable constructor.
        var hashUpdated = UpdateHash();
        if (hashUpdated)
        {
            _logger.Warn("Unexpected Hash update - should have happened on 'setoption'\");");
        }

        // We don't need to reset the main engine in case of hash update
        // because it was already reset there, but whatever
        _mainEngine.NewGame();

        // We don't need to reset the extra engines in case of hash or threads update
        // because they were already reset there, but whatever
        foreach (var worker in _extraWorkers)
        {
            worker.Engine.NewGame();
        }

        // During the first run, TT is cleared at the end of the constructor
        if (!_firstRun && !hashUpdated)
        {
            _tt.Clear();
        }
        _firstRun = false;

        sw.Stop();
        _logger.Info("ucinewgame duration: {Time}ms", sw.ElapsedMilliseconds);

        ForceGCCollection();
    }

    public bool UpdateThreads()
    {
        if (_searchThreadsCount != Configuration.EngineSettings.Threads)
        {
            _logger.Info("Updating search thread count ({CurrentCount} thread(s) -> {NewCount} thread(s))", _searchThreadsCount, Configuration.EngineSettings.Threads);
            _engineWriter.TryWrite($"info string Updating search thread count ({_searchThreadsCount} thread(s) -> {Configuration.EngineSettings.Threads} thread(s))");

            // Before invoking AllocateExtraEngines
            _searchThreadsCount = Configuration.EngineSettings.Threads;

            AllocateExtraEngines();

            return true;
        }

        return false;
    }

    public bool UpdateHash()
    {
        if (_tt.SizeMBs != Configuration.EngineSettings.TranspositionTableSize
            && _tt.RequestedSizeMBs != Configuration.EngineSettings.TranspositionTableSize)
        {
            _logger.Info("Resizing TT ({CurrentSize} MB -> {NewSize} MB)", _tt.SizeMBs, Configuration.EngineSettings.TranspositionTableSize);
            _engineWriter.TryWrite($"info string Resizing TT ({_tt.SizeMBs} MB -> {Configuration.EngineSettings.TranspositionTableSize} MB)");

            _tt.Release();
            _tt = new();

            if (_tt.SizeMBs != Configuration.EngineSettings.TranspositionTableSize)
            {
                _engineWriter.TryWrite($"info string Using only {_tt.SizeMBs} MB for TT (instead of {Configuration.EngineSettings.TranspositionTableSize} MB) due to an issue during allocation");
            }

            _tt.Clear();

#pragma warning disable S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods
            _mainEngine.Dispose();
#pragma warning restore S2952 // Classes should "Dispose" of members from the classes' own "Dispose" methods
            _mainEngine = new Engine(MainEngineId, _engineWriter, in _tt);

            // We need extra engines to know about the new TT
            AllocateExtraEngines();

            return true;
        }

        return false;
    }

    public void Quit()
    {
        var averageDepth = _mainEngine.AverageDepth;
        if (averageDepth > 0 && averageDepth < int.MaxValue)
        {
            _logger.Info("Average depth: {0}", averageDepth);
        }
    }

    public async ValueTask RunBench(int depth)
    {
        using var engine = new Engine(-1, SilentChannelWriter<object>.Instance, in _tt);
        var results = engine.Bench(depth);

        // Can't use engine, or results won't be printed
        await _mainEngine.PrintBenchResults(results);
    }

    public async ValueTask RunVerboseBench(int depth)
    {
        using var engine = new Engine(-1, _engineWriter, in _tt);
        var results = engine.Bench(depth);

        await engine.PrintBenchResults(results);
    }

    public void GenFens(GenFensCommand genFensCommand)
    {
        _logger.Info("{Positions} requested, with seed {Seed} for book {Book}, extra params {Extra}", genFensCommand.Count, genFensCommand.Seed, genFensCommand.Book, genFensCommand.Extra);

        bool generateFromBook = !string.Equals(genFensCommand.Book, GenFensCommand.NoBook, StringComparison.OrdinalIgnoreCase);
        int lineCount = 0;

        IEnumerable<string> bookLines = [];
        string bookPath = string.Empty;

        if (generateFromBook)
        {
            bookPath = Path.Combine(Directory.GetCurrentDirectory(), genFensCommand.Book);

            if (!File.Exists(bookPath))
            {
                _logger.Error("Book file {Book} not found", bookPath);
                return;
            }

            if (genFensCommand.Book.ContainsAny(Constants.FRCStringSearchValues))
            {
                Configuration.EngineSettings.IsChess960 = true;
                _logger.Info("(D)FRC book detected: {Book}, enabling UCI_Chess960", genFensCommand.Book);
            }

            bookLines = File.ReadLines(bookPath);
            lineCount = bookLines.Count();
        }

        using var engine = new Engine(-1, SilentChannelWriter<object>.Instance, in _tt);

        var maxAllowedEval = Configuration.EngineSettings.Datagen_GenFens_MaxEval;
        var searchConstraints = new SearchConstraints(SearchConstraints.DefaultHardLimitTimeBound, SearchConstraints.DefaultSoftLimitTimeBound, Configuration.EngineSettings.Datagen_GenFens_Depth, SearchConstraints.DefaultMaxNodes, []);

        var rnd = new Random(genFensCommand.Seed);

        var positionsToGenerate = genFensCommand.Count;
        while (positionsToGenerate > 0)
        {
            string sourceFEN = Constants.InitialPositionFEN;
            int randomMovesCount;

            if (generateFromBook)
            {
                sourceFEN = bookLines.ElementAt(rnd.Next(0, lineCount - 1));

                var minMoves = Configuration.EngineSettings.Datagen_GenFens_Book_MinMoves;
                var maxMoves = Configuration.EngineSettings.Datagen_GenFens_Book_MaxMoves;
                randomMovesCount = Random.Shared.Next(minMoves, maxMoves + 1);
            }
            else
            {
                var baseMoves = Configuration.EngineSettings.Datagen_GenFens_NoBook_BaseMoves;
                randomMovesCount = baseMoves + (Random.Shared.Next() % 2);
            }

            var startposFEN = GenerateDatagenStartpos(rnd, sourceFEN, randomMovesCount);

            engine.AdjustPosition($"position fen {startposFEN}");
            _tt.BumpAge();

            var searchResult = engine.Search(in searchConstraints, isPondering: false, _absoluteSearchCancellationTokenSource.Token, CancellationToken.None);

            if (searchResult is null || Math.Abs(searchResult.Score) > maxAllowedEval)
            {
                continue;
            }

            _engineWriter.TryWrite($"info string genfens {startposFEN}");
            --positionsToGenerate;
        }

        string GenerateDatagenStartpos(Random rnd, string fen, int moveCount)
        {
            using var game = new Game(fen);
            var position = game.CurrentPosition;

            // We purposedly use the shared one here, since it isn't critical
            var movesCount = moveCount;

            bool success = false;
            while (!success)
            {
                success = true;
                for (int halfMoveIndex = 0; halfMoveIndex < movesCount; halfMoveIndex++)
                {
                    var randomMove = PickRandomMove(position, rnd);

                    if (randomMove == 0)
                    {
                        _logger.Warn("We found ourselves in {Position}, restarting startpos search", game.FEN);
                        // Terminal position reached, let's just start over
                        success = false;
                        break;
                    }

                    game.MakeMove(randomMove);

                    if (!position.WasProduceByAValidMove())
                    {
                        throw new LynxException("Error in datagens implementation");
                    }
                }
            }

            // Using game.FEN here would return half and full move counters, which.. for some reason appears to be bad for datagen
            return game.CurrentPosition.FEN();
        }

        static int PickRandomMove(Position position, Random rnd)
        {
            Span<Move> moves = stackalloc Move[Constants.MaxNumberOfPseudolegalMovesInAPosition];
            Span<Move> legalMoves = stackalloc Move[Constants.MaxNumberOfPseudolegalMovesInAPosition];
            var pseudoLegalMoves = MoveGenerator.GenerateAllMoves(position, moves);

            // Filter out pseudolegal but not-legal moves
            int legalMovesCount = 0;
            Span<int> movesByPiece = stackalloc int[12];
            movesByPiece.Clear();
            foreach (var pseudoLegalMove in pseudoLegalMoves)
            {
                var gameState = position.MakeMove(pseudoLegalMove);

                if (position.WasProduceByAValidMove())
                {
                    legalMoves[legalMovesCount++] = pseudoLegalMove;
                    movesByPiece[pseudoLegalMove.Piece() % 6]++;
                }

                position.UnmakeMove(pseudoLegalMove, gameState);
            }

            legalMoves = legalMoves[..legalMovesCount];

            // Shuffle legal moves
            rnd.Shuffle(legalMoves);

            if (!Configuration.EngineSettings.Datagen_GenFens_UsePieceProbabilities)
            {
                // Pick one legal move that doesn't lead to a terminal position
                foreach (var randomMove in legalMoves)
                {
                    var gameState = position.MakeMove(randomMove);

                    var nextPositionHasAnyLegalMoves = MoveGenerator.CanGenerateAtLeastAValidMove(position);

                    position.UnmakeMove(randomMove, gameState);

                    if (nextPositionHasAnyLegalMoves)
                    {
                        return randomMove;
                    }
                }
            }
            else
            {
                var piecesToVisit = 0;
                foreach (var pieceCount in movesByPiece)
                {
                    if (pieceCount != 0)
                    {
                        ++piecesToVisit;
                    }
                }

                int piecesVisited = 0;

                // We first try all pieces, before discarding the position (by returning 0)
                while (piecesVisited != piecesToVisit)
                {
                    // Choose the piece for each move
                    int pieceToUse = (int)Piece.K;

                    var n = rnd.Next(0, 100);
                    if (n <= Configuration.EngineSettings.Datagen_GenFens_PieceProbabilities_Pawns)
                    {
                        pieceToUse = (int)Piece.P;
                    }
                    else if (n <= Configuration.EngineSettings.Datagen_GenFens_PieceProbabilities_Knights)
                    {
                        pieceToUse = (int)Piece.N;
                    }
                    else if (n <= Configuration.EngineSettings.Datagen_GenFens_PieceProbabilities_Bishops)
                    {
                        pieceToUse = (int)Piece.B;
                    }
                    else if (n <= Configuration.EngineSettings.Datagen_GenFens_PieceProbabilities_Rooks)
                    {
                        pieceToUse = (int)Piece.R;
                    }
                    else if (n <= Configuration.EngineSettings.Datagen_GenFens_PieceProbabilities_Queen)
                    {
                        pieceToUse = (int)Piece.Q;
                    }

                    if (movesByPiece[pieceToUse] != 0)
                    {
                        ++piecesVisited;
                        movesByPiece[pieceToUse] = 0;
                    }

                    // Pick one legal move that doesn't lead to a terminal position and that matches pieceToUse
                    foreach (var randomMove in legalMoves)
                    {
                        var piece = randomMove.Piece();
                        if (piece != pieceToUse && piece != (pieceToUse + 6))
                        {
                            continue;
                        }

                        var gameState = position.MakeMove(randomMove);

                        var nextPositionHasAnyLegalMoves = MoveGenerator.CanGenerateAtLeastAValidMove(position);

                        position.UnmakeMove(randomMove, gameState);

                        if (nextPositionHasAnyLegalMoves)
                        {
                            return randomMove;
                        }
                    }
                }
            }

            return 0;
        }
    }

    /// <summary>
    /// Removes existing <see cref="_extraWorkers"/> (and the engines they own) and allocates new ones based on <see cref="_searchThreadsCount"/>
    /// </summary>
    private void AllocateExtraEngines()
    {
        // _searchThreadsCount includes _mainEngine
        const int mainEngineOffset = 1;

        DisposeExtraWorkers();

        if (_searchThreadsCount > 1)
        {
            _extraWorkers = new SearchWorker[_searchThreadsCount - mainEngineOffset];

            for (int i = 0; i < _searchThreadsCount - mainEngineOffset; ++i)
            {
                _extraWorkers[i] = new SearchWorker(i + 2,
#if MULTITHREAD_DEBUG
                _logger.IsDebugEnabled
                    ? _engineWriter
                    : SilentChannelWriter<object>.Instance,
#else
                    SilentChannelWriter<object>.Instance,
#endif
                    in _tt);
            }
        }
        else
        {
            _extraWorkers = [];
        }
    }

    private void DisposeExtraWorkers()
    {
        // Stopping all of them before invoking .Dispose() allows their threads to stop concurrently, instead of potentially waiting for the timeout of each one sequentially
        // Not that they should ever timeout, because searches shouldn't be in progress, but just in case
        foreach (var worker in _extraWorkers)
        {
            worker.Stop();
        }

        foreach (var worker in _extraWorkers)
        {
            worker.Dispose();
        }
    }

    private static unsafe void InitializeStaticClasses()
    {
        _ = PVTable.Indexes[0];
        _ = Attacks.KingAttacks;
        _ = ZobristTable.SideHash();
        _ = Masks.IsolatedPawnMasks;
        _ = EvaluationConstants.HistoryBonus[1];
        _ = SearchTablesPinned.HistoryBonus;
        _ = MoveGenerator.Init();
        _ = GoCommand.Init();
        _ = MoveExtensions.UCIString(0);
        _ = Cuckoo.Count;
    }

    internal static void OnSearchParametersChanged() => _pendingTablesRebuild = true;

    /// <summary>
    /// Some search params are used to build static tables, so those tables need to be rebuilt if the params change (i.e. via UCI setoption command)
    /// </summary>
    internal static void RebuildStaticTables()
    {
        if (_pendingTablesRebuild)
        {
            SearchTablesPinned.Refresh();
            ZobristTable.Refresh50mrTable();

            _pendingTablesRebuild = false;
        }
    }

    private static void ForceGCCollection()
    {
#pragma warning disable S1215 // "GC.Collect" should not be called
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced);
        GC.WaitForPendingFinalizers();
#pragma warning restore S1215 // "GC.Collect" should not be called
    }

#pragma warning disable S1144, RCS1213 // Unused private types or members should be removed - used in Release mode
    private void Warmup()
    {
        _logger.Debug("Warming-up engine");
        var sw = Stopwatch.StartNew();

        var warmupCount = Math.Min(8, _extraWorkers.Length + 1);

        Parallel.For(0, warmupCount, i =>
        {
            var silentEngineWriter = Channel.CreateUnbounded<object>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false }).Writer;
            using var engine = new Engine(-i, silentEngineWriter, in _tt);

            engine.Warmup();
        });

        _logger.Info("Warm-up time:\t{0} ms", sw.ElapsedMilliseconds);
    }
#pragma warning restore S1144, RCS1213 // Unused private types or members should be removed

    private void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                _mainEngine.Dispose();

                DisposeExtraWorkers();

                _absoluteSearchCancellationTokenSource.Dispose();
                _searchCancellationTokenSource.Dispose();

                _tt.Release();
            }
            _disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
    }
}
