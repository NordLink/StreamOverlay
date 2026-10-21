public class OverlayStateService
{
    public OverlayChannelInfoDto? LastChannelInfo { get; private set; }

    public OverlayViewerCountDto? LastViewerCount { get; private set; }

    public TwitchStatusDto? LastTwitchStatus { get; private set; }

    public void SetChannelInfo(OverlayChannelInfoDto info)
    {
        LastChannelInfo = info;
    }

    public void SetViewerCount(OverlayViewerCountDto count)
    {
        LastViewerCount = count;
    }

    public void SetTwitchStatus(TwitchStatusDto status)
    {
        LastTwitchStatus = status;
    }
}