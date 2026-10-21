public class TwitchStatusService
{
    private readonly IOverlayBroadcastService _broadcast;

    private bool _isAuthenticated;
    private bool _isChatConnected;

    public bool IsAuthenticated => _isAuthenticated;
    public bool IsChatConnected => _isChatConnected;

    public TwitchStatusService(
        IOverlayBroadcastService broadcast)
    {
        _broadcast = broadcast;
    }

    public async Task SetAuthenticationAsync(
        bool value,
        CancellationToken ct = default)
    {
        if (_isAuthenticated == value)
            return;

        _isAuthenticated = value;

        await BroadcastAsync(ct);
    }

    public async Task SetChatConnectedAsync(
        bool value,
        CancellationToken ct = default)
    {
        if (_isChatConnected == value)
            return;

        _isChatConnected = value;

        await BroadcastAsync(ct);
    }

    private Task BroadcastAsync(
        CancellationToken ct)
    {
        return _broadcast.SendTwitchStatusAsync(
            new TwitchStatusDto(
                _isAuthenticated,
                _isChatConnected),
            ct);
    }
}