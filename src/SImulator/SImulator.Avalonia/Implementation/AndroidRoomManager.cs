using SImulator.ViewModel;
using SImulator.ViewModel.ButtonManagers;
using SImulator.ViewModel.Contracts;
using System.Text;
using System.Text.Json;
using Utils;

namespace SImulator.Implementation;

/// <summary>Connects the simulator to an Android room acting as the button server.</summary>
internal sealed class AndroidRoomManager : ButtonManagerBase, ICommandExecutor
{
    private readonly HttpClient _client;
    private readonly IPlatformService _platform;
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<string> _excluded = [];
    private readonly HashSet<string> _answered = [];
    private readonly HashSet<string> _reportedLate = [];
    private readonly HashSet<string> _buzzed = [];
    private readonly Dictionary<string, int> _limits = [];
    private readonly object _gate = new();
    private string _token = "";
    private Task _loop = Task.CompletedTask;
    private string _mode = "";
    private string? _buzzer;
    private int _generation;

    private AndroidRoomManager(Uri endpoint, IButtonManagerListener listener, IPlatformService platform)
        : base(listener)
    {
        _platform = platform;
        _client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = endpoint,
            Timeout = TimeSpan.FromSeconds(3),
            MaxResponseContentBufferSize = 256 * 1024
        };
    }

    /// <summary>Join as moderator and clear any stale prompt before accepting input.</summary>
    public static async Task<AndroidRoomManager> CreateAsync(
        string address, IButtonManagerListener listener, IPlatformService platformService)
    {
        address = address.Trim();
        if (!address.Contains("://")) address = "http://" + address;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != "http"
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || uri.AbsolutePath != "/")
        {
            throw new ArgumentException("Введите адрес комнаты Android в формате http://192.168.1.25:8787");
        }

        var manager = new AndroidRoomManager(new Uri(uri, "/api"), listener, platformService);
        try
        {
            var joined = await manager.RequestAsync(new { op = "join", role = "host" });
            manager._token = joined.GetProperty("token").GetString()!;
            await manager.CloseAsync();
            manager._loop = Task.Run(manager.RunAsync);
            return manager;
        }
        catch
        {
            if (manager._token.Length > 0) await manager.LeaveAsync().ConfigureAwait(false);
            manager._client.Dispose();
            manager._stop.Dispose();
            throw;
        }
    }

    public override bool ArePlayersManaged() => true;
    public override ICommandExecutor TryGetCommandExecutor() => this;
    public override void DisconnectPlayerById(string id, string name) { lock (_gate) _excluded.Add(id); }
    public void OnStage(string stageName) => Stop();

    public override bool Start()
    {
        lock (_gate)
        {
            _buzzed.Clear();
            ChangeMode("buzz");
        }
        return true;
    }

    public override void Stop()
    {
        lock (_gate)
        {
            _limits.Clear();
            ChangeMode("");
        }
    }

    public void AskStake(string connectionId, int maximum)
    {
        lock (_gate)
        {
            if (_mode != "bids")
            {
                ChangeMode("bids");
                _limits.Clear();
            }
            _limits[connectionId] = maximum;
        }
    }

    public void AskTextAnswer()
    {
        lock (_gate)
        {
            ChangeMode(Listener is GameViewModel { IsUniqueQuestion: true } ? "unique"
                : _mode == "bids" ? "stake" : "text");
        }
    }

    public void AskOralAnswer(string connectionId)
    {
        lock (_gate)
        {
            _buzzed.Add(connectionId);
            _buzzer = connectionId;
            _generation++;
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            // After a wrong oral answer the same question reopens for other players.
            if (_mode != "buzz") ChangeMode("");
        }
    }

    private void ChangeMode(string mode)
    {
        _generation++;
        _mode = mode;
        _buzzer = null;
        _answered.Clear();
        _reportedLate.Clear();
    }

    private async Task<JsonElement> RequestAsync(object command, CancellationToken ct = default)
    {
        // NanoHTTPD expects Content-Length, so send a buffered body.
        using var body = new StringContent(JsonSerializer.Serialize(command), Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync("", body, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var result = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsByteArrayAsync(ct));
        if (result.TryGetProperty("error", out var error))
            throw new InvalidOperationException(error.GetString());
        return result;
    }

    private Task<JsonElement> CloseAsync() => RequestAsync(new
    {
        op = "publish", token = _token, reset = true,
        state = new { simulator = true, open = false, stage = "result", changes = Array.Empty<int>() }
    });

    private sealed record Prompt(int Generation, string State);

    // Listener access stays on the same UI scheduler used by WebManagerNew.
    private Prompt Update(JsonElement poll, int activeGeneration, int activeRound)
    {
        lock (_gate)
        {
            var game = Listener as GameViewModel;
            foreach (var entry in poll.GetProperty("players").EnumerateArray())
            {
                var id = entry.GetProperty("id").GetString()!;
                if (!_excluded.Contains(id) && !Listener.GamePlayers.Any(p => p.Id == id && p.IsConnected))
                    Listener.TryConnectPlayer(entry.GetProperty("name").GetString()!, id);
            }

            var players = Listener.GamePlayers.Where(p => p.IsConnected && p.Id != null && !_excluded.Contains(p.Id))
                .ToDictionary(p => p.Id!);
            bool canBuzz = game?.CanBuzz ?? _buzzer == null;
            if (_mode == "buzz" && canBuzz && _buzzer != null) ChangeMode("buzz");

            if (_generation == activeGeneration && poll.GetProperty("round").GetInt32() == activeRound)
            {
                if (_buzzer != null && game != null && _platform is AvaloniaPlatformManager platform
                    && poll.TryGetProperty("lateBuzzes", out var lateBuzzes))
                {
                    foreach (var late in lateBuzzes.EnumerateArray())
                    {
                        var id = late.GetProperty("id").GetString()!;
                        if (id != _buzzer && players.TryGetValue(id, out var player) && _reportedLate.Add(id))
                            platform.ShowLateBuzz(game.Players.IndexOf(player), player.Name, late.GetProperty("lateMs").GetInt32());
                    }
                }

                foreach (var item in poll.GetProperty("events").EnumerateArray())
                {
                    var id = item.GetProperty("id").GetString()!;
                    if (!players.TryGetValue(id, out var player) || !_answered.Add(id)
                        || !item.GetProperty("data").TryGetProperty("value", out var value)) continue;
                    if (_mode == "buzz" && canBuzz && !_buzzed.Contains(id) && value.ValueKind == JsonValueKind.True)
                    {
                        if (Listener.OnPlayerPressed(player)) break;
                    }
                    else if (_mode == "bids" && _limits.TryGetValue(id, out var max)
                        && int.TryParse(value.ToString(), out var stake) && stake >= 1 && stake <= max)
                        Listener.OnPlayerStake(player.Name, stake);
                    else if ((_mode is "unique" or "text" || _mode == "stake" && player.Stake > 0)
                        && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()))
                        Listener.OnPlayerAnswered(player.Name, value.GetString()!, false);
                }
            }

            var open = _mode != "" && (_mode != "buzz" || canBuzz && _buzzer == null);
            var eligible = players.Keys.Where(id => _mode switch
            {
                "buzz" => !_buzzed.Contains(id),
                "bids" => _limits.ContainsKey(id),
                "stake" => players[id].Stake > 0,
                _ => true
            }).ToArray();
            var state = new
            {
                simulator = true, open, eligible, buzzer = _buzzer,
                mode = _mode == "bids" ? "stake" : _mode,
                stage = _mode == "bids" ? "stakes" : open || _buzzer != null ? "ask"
                    : game?.UniqueReview != null ? "review" : "result",
                price = game?.Price ?? 0, limits = _limits, changes = Array.Empty<int>(),
                scores = players.ToDictionary(p => p.Key, p => p.Value.Sum)
            };
            return new Prompt(_generation, JsonSerializer.Serialize(state));
        }
    }

    private async Task RunAsync()
    {
        var ct = _stop.Token;
        int round = -1;
        Prompt? last = null;
        int failures = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var poll = await RequestAsync(new { op = "poll", token = _token }, ct);
                var next = await Task.Factory.StartNew(() => Update(poll, last?.Generation ?? -1, round),
                    ct, TaskCreationOptions.DenyChildAttach, UI.Scheduler ?? TaskScheduler.Default);
                if (last != next)
                {
                    var state = JsonSerializer.Deserialize<JsonElement>(next.State);
                    var result = await RequestAsync(new
                    {
                        op = "publish", token = _token, state, reset = last?.Generation != next.Generation
                    }, ct);
                    round = result.GetProperty("round").GetInt32();
                    last = next;
                }
                failures = 0;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
            {
                if (ct.IsCancellationRequested) break;
                if (++failures == 3) Notify("Нет связи с комнатой Android. Повторяю подключение.");
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested) Notify("Комната Android: " + ex.Message);
                break;
            }

            await Task.Delay(failures > 0 ? 1000 : 90, ct);
        }
    }

    private void Notify(string text) => UI.Execute(() => _platform.ShowMessage(text), _ => { });

    private async Task LeaveAsync()
    {
        try { await RequestAsync(new { op = "leave", token = _token }).ConfigureAwait(false); }
        catch (Exception ex) { Notify("Не удалось освободить место ведущего в комнате Android: " + ex.Message); }
    }

    public override async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        try { await _loop.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        try { await CloseAsync().ConfigureAwait(false); }
        catch (Exception ex) { Notify("Не удалось закрыть вопрос в комнате Android: " + ex.Message); }
        await LeaveAsync().ConfigureAwait(false);
        _client.Dispose();
        _stop.Dispose();
    }
}
