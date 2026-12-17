using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.State;
using E = ShareMyDesktop.Core.State.BroadcastEvent;

namespace ShareMyDesktop.Core.Tests;

// Une ligne de test par ligne de la table état × événement du document de conception.
public class BroadcastControllerTests
{
    private static readonly BroadcastState Neutral = BroadcastState.Initial;
    private static readonly BroadcastState ScreenStarting = new(BroadcastMode.Screen, false, @"\\.\DISPLAY1", SourceGeneration: 1);
    private static readonly BroadcastState ScreenLive = ScreenStarting with { IsLive = true };
    private static readonly BroadcastState CameraStarting = new(BroadcastMode.Camera, SourceGeneration: 1);
    private static readonly BroadcastState CameraLive = CameraStarting with { IsLive = true };
    private static readonly BroadcastState ImageState = new(BroadcastMode.Image, ImagePath: @"C:\img.png", SourceGeneration: 1);

    private static BroadcastState Unavailable(UnavailableReason reason) =>
        new(BroadcastMode.Unavailable, Reason: reason, SourceGeneration: 1);

    private static BroadcastState[] States =>
    [
        Neutral, ScreenStarting, ScreenLive, CameraStarting, CameraLive, ImageState,
        Unavailable(UnavailableReason.SessionLocked), Unavailable(UnavailableReason.SecureDesktop),
        Unavailable(UnavailableReason.Suspended), Unavailable(UnavailableReason.MonitorLost),
        Unavailable(UnavailableReason.CaptureStalled), Unavailable(UnavailableReason.GpuDeviceLost),
        Unavailable(UnavailableReason.CameraLost), Unavailable(UnavailableReason.CameraBusy),
        Unavailable(UnavailableReason.CameraAccessDenied),
    ];

    public static TheoryData<BroadcastState> AllStates() => new(States);

    public static TheoryData<BroadcastState> NonSessionStates() => new(States.Where(s => !s.IsSessionUnavailable));

    public static TheoryData<BroadcastState> SessionStates() =>
    [
        Unavailable(UnavailableReason.SessionLocked), Unavailable(UnavailableReason.SecureDesktop), Unavailable(UnavailableReason.Suspended),
    ];

    [Fact]
    public void Starts_in_Neutral()
    {
        var controller = new BroadcastController();
        Assert.Equal(BroadcastMode.Neutral, controller.State.Mode);
        Assert.False(controller.IsScreenBroadcasting);
        Assert.Equal(ContentKind.Neutral, controller.State.PublishedContent);
    }

    [Theory]
    [MemberData(nameof(AllStates))]
    public void Stop_from_any_state_goes_to_Neutral(BroadcastState state)
    {
        TransitionResult r = BroadcastController.Apply(state, new E.Stop());
        Assert.True(r.Handled);
        Assert.Equal(BroadcastMode.Neutral, r.Next.Mode);
        Assert.Equal(ContentKind.Neutral, r.Next.PublishedContent);
        Assert.Equal(state.HasCaptureSource, r.SourceChanged);
    }

    [Theory]
    [MemberData(nameof(NonSessionStates))]
    public void Session_events_go_to_session_Unavailable(BroadcastState state)
    {
        Assert.Equal(UnavailableReason.SessionLocked, BroadcastController.Apply(state, new E.SessionLocked()).Next.Reason);
        Assert.Equal(UnavailableReason.SecureDesktop, BroadcastController.Apply(state, new E.SecureDesktopEntered()).Next.Reason);
        BroadcastState suspended = BroadcastController.Apply(state, new E.Suspended()).Next;
        Assert.Equal(UnavailableReason.Suspended, suspended.Reason);
        Assert.Equal(ContentKind.Neutral, suspended.PublishedContent);
        Assert.False(suspended.HasCaptureSource);
    }

    [Theory]
    [MemberData(nameof(SessionStates))]
    public void Session_return_goes_to_Neutral_without_resuming_screen(BroadcastState state)
    {
        foreach (BroadcastEvent evt in new BroadcastEvent[] { new E.SessionUnlocked(), new E.SecureDesktopLeft(), new E.Resumed() })
        {
            TransitionResult r = BroadcastController.Apply(state, evt);
            Assert.True(r.Handled);
            Assert.Equal(BroadcastMode.Neutral, r.Next.Mode);
        }
    }

    [Theory]
    [MemberData(nameof(SessionStates))]
    public void Selections_are_ignored_while_session_unavailable(BroadcastState state)
    {
        foreach (BroadcastEvent evt in new BroadcastEvent[] { new E.SelectScreen("m"), new E.SelectCamera(), new E.SelectImage("x.png") })
        {
            TransitionResult r = BroadcastController.Apply(state, evt);
            Assert.False(r.Handled);
            Assert.Equal(state, r.Next);
        }
    }

    [Theory]
    [MemberData(nameof(NonSessionStates))]
    public void SelectScreen_starts_screen_with_neutral_until_first_frame(BroadcastState state)
    {
        TransitionResult r = BroadcastController.Apply(state, new E.SelectScreen(@"\\.\DISPLAY2"));
        Assert.Equal(BroadcastMode.Screen, r.Next.Mode);
        Assert.False(r.Next.IsLive);
        Assert.Equal(@"\\.\DISPLAY2", r.Next.MonitorId);
        Assert.Equal(ContentKind.Neutral, r.Next.PublishedContent);
        Assert.False(r.Next.IsScreenBroadcasting);
        Assert.True(r.SourceChanged);
    }

    [Fact]
    public void SourceStarted_makes_screen_live()
    {
        TransitionResult r = BroadcastController.Apply(ScreenStarting, new E.SourceStarted(1));
        Assert.True(r.Next.IsScreenBroadcasting);
        Assert.Equal(ContentKind.Screen, r.Next.PublishedContent);
        Assert.False(r.SourceChanged);
    }

    [Fact]
    public void SourceStarted_from_old_generation_is_ignored()
    {
        TransitionResult r = BroadcastController.Apply(ScreenStarting, new E.SourceStarted(0));
        Assert.False(r.Handled);
        Assert.False(r.Next.IsScreenBroadcasting);
    }

    [Theory]
    [MemberData(nameof(NonSessionStates))]
    public void SelectCamera_starts_camera_then_live_on_first_frame(BroadcastState state)
    {
        BroadcastState starting = BroadcastController.Apply(state, new E.SelectCamera()).Next;
        Assert.Equal(BroadcastMode.Camera, starting.Mode);
        Assert.Equal(ContentKind.Neutral, starting.PublishedContent);
        BroadcastState live = BroadcastController.Apply(starting, new E.SourceStarted(starting.SourceGeneration)).Next;
        Assert.Equal(ContentKind.Camera, live.PublishedContent);
        Assert.False(live.IsScreenBroadcasting);
    }

    [Theory]
    [MemberData(nameof(NonSessionStates))]
    public void SelectImage_shows_image_or_neutral_with_message(BroadcastState state)
    {
        TransitionResult ok = BroadcastController.Apply(state, new E.SelectImage(@"C:\a.png"));
        Assert.Equal(BroadcastMode.Image, ok.Next.Mode);
        Assert.Equal(ContentKind.Image, ok.Next.PublishedContent);

        TransitionResult bad = BroadcastController.Apply(state, new E.SelectImage(@"C:\a.png", Loaded: false));
        Assert.Equal(BroadcastMode.Neutral, bad.Next.Mode);
        Assert.NotNull(bad.Message);

        Assert.Equal(BroadcastMode.Neutral, BroadcastController.Apply(state, new E.SelectImage(null)).Next.Mode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Screen_MonitorLost_publishes_neutral(bool live)
    {
        BroadcastState s = live ? ScreenLive : ScreenStarting;
        BroadcastState next = BroadcastController.Apply(s, new E.SourceFailed(1, UnavailableReason.MonitorLost)).Next;
        Assert.Equal(UnavailableReason.MonitorLost, next.Reason);
        Assert.Equal(ContentKind.Neutral, next.PublishedContent);
    }

    [Fact]
    public void Screen_stalled_publishes_unavailable()
    {
        BroadcastState next = BroadcastController.Apply(ScreenLive, new E.SourceStalled(1)).Next;
        Assert.Equal(UnavailableReason.CaptureStalled, next.Reason);
        Assert.Equal(ContentKind.Unavailable, next.PublishedContent);
    }

    // Erreur de capture autre que le GPU, ou aucune image dans le délai de démarrage.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Screen_capture_failure_publishes_unavailable(bool live)
    {
        BroadcastState s = live ? ScreenLive : ScreenStarting;
        BroadcastState next = BroadcastController.Apply(s, new E.SourceFailed(1, UnavailableReason.CaptureStalled)).Next;
        Assert.Equal(UnavailableReason.CaptureStalled, next.Reason);
        Assert.Equal(ContentKind.Unavailable, next.PublishedContent);
    }

    [Fact]
    public void CaptureStalled_failure_in_camera_state_is_ignored()
    {
        Assert.False(BroadcastController.Apply(CameraStarting, new E.SourceFailed(1, UnavailableReason.CaptureStalled)).Handled);
    }

    [Theory]
    [MemberData(nameof(CaptureStates))]
    public void GpuDeviceLost_publishes_unavailable(BroadcastState state)
    {
        BroadcastState next = BroadcastController.Apply(state, new E.SourceFailed(1, UnavailableReason.GpuDeviceLost)).Next;
        Assert.Equal(UnavailableReason.GpuDeviceLost, next.Reason);
        Assert.Equal(ContentKind.Unavailable, next.PublishedContent);
    }

    public static TheoryData<BroadcastState> CaptureStates() => [ScreenStarting, ScreenLive, CameraStarting, CameraLive];

    [Theory]
    [InlineData(UnavailableReason.CameraLost)]
    [InlineData(UnavailableReason.CameraBusy)]
    [InlineData(UnavailableReason.CameraAccessDenied)]
    public void Camera_failures_publish_unavailable(UnavailableReason reason)
    {
        foreach (BroadcastState s in new[] { CameraStarting, CameraLive })
        {
            BroadcastState next = BroadcastController.Apply(s, new E.SourceFailed(1, reason)).Next;
            Assert.Equal(reason, next.Reason);
            Assert.Equal(ContentKind.Unavailable, next.PublishedContent);
        }
    }

    [Fact]
    public void Camera_failure_in_screen_state_is_ignored()
    {
        TransitionResult r = BroadcastController.Apply(ScreenLive, new E.SourceFailed(1, UnavailableReason.CameraBusy));
        Assert.False(r.Handled);
        Assert.Equal(ScreenLive, r.Next);
    }

    [Fact]
    public void ReadersLost_only_in_live_screen()
    {
        Assert.Equal(BroadcastMode.Neutral, BroadcastController.Apply(ScreenLive, new E.ReadersLost()).Next.Mode);
        Assert.False(BroadcastController.Apply(ScreenStarting, new E.ReadersLost()).Handled);
        Assert.False(BroadcastController.Apply(CameraLive, new E.ReadersLost()).Handled);
    }

    [Theory]
    [InlineData(UnavailableReason.MonitorLost)]
    [InlineData(UnavailableReason.CaptureStalled)]
    [InlineData(UnavailableReason.CameraLost)]
    public void Other_unavailable_has_no_automatic_return(UnavailableReason reason)
    {
        BroadcastState s = Unavailable(reason);
        Assert.False(BroadcastController.Apply(s, new E.SessionUnlocked()).Handled);
        Assert.False(BroadcastController.Apply(s, new E.Resumed()).Handled);
        Assert.False(BroadcastController.Apply(s, new E.SourceStarted(1)).Handled);
        Assert.Equal(BroadcastMode.Screen, BroadcastController.Apply(s, new E.SelectScreen("m")).Next.Mode);
    }

    [Fact]
    public void Absent_combination_leaves_state_unchanged()
    {
        TransitionResult r = BroadcastController.Apply(Neutral, new E.SessionUnlocked());
        Assert.False(r.Handled);
        Assert.Same(Neutral, r.Next);
        Assert.NotNull(r.Message);
    }

    [Fact]
    public void Lock_then_unlock_does_not_resume_screen()
    {
        var c = new BroadcastController();
        c.Handle(new E.SelectScreen("m"));
        c.Handle(new E.SourceStarted(c.State.SourceGeneration));
        Assert.True(c.IsScreenBroadcasting);
        c.Handle(new E.SessionLocked());
        c.Handle(new E.SecureDesktopEntered()); // l'écran de verrouillage est aussi un bureau sécurisé
        c.Handle(new E.SessionUnlocked());
        Assert.Equal(BroadcastMode.Neutral, c.State.Mode);
        Assert.False(c.IsScreenBroadcasting);
    }
}
