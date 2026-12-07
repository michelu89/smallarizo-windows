using Smallarizo.Core;
using Smallarizo.Shell;

namespace Smallarizo.App;

public sealed partial class PanelWindow
{
    bool UsesFade(Rect hiddenFrame)
    {
        if (!App.AnimationsEnabled) return true;
        var screen = Screen();
        foreach (var other in Screens.All())
        {
            if (other.Bounds == screen.Bounds) continue;
            var b = other.Bounds;
            if (hiddenFrame.X < b.Right && hiddenFrame.Right > b.Left && hiddenFrame.Y < b.Bottom && hiddenFrame.Bottom > b.Top) return true;
        }
        return false;
    }

    void SlideIn()
    {
        var target = TargetFrame();
        var screen = Screen();
        var hidden = PanelPlacement.HiddenFrame(target, state.Settings.PanelPosition, screen.Bounds);
        var fade = UsesFade(hidden);
        var from = animation?.Hiding == true && currentFrame is Rect current ? current : fade ? target : hidden;
        Move(from);
        root.Opacity = fade ? 0 : 1;
        if (!shown)
        {
            shown = true;
            ShellActions.ShowWithoutActivating(WindowHandle, true);
        }
        handleSuppressedByFullscreen = false;
        UpdateHandle();
        Begin(new Animation(from, target, DateTime.UtcNow, false, fade));
    }

    void SlideOut()
    {
        if (!shown) return;
        var from = currentFrame ?? TargetFrame();
        var hidden = PanelPlacement.HiddenFrame(from, state.Settings.PanelPosition, Screen().Bounds);
        var fade = UsesFade(hidden);
        Begin(new Animation(from, fade ? from : hidden, DateTime.UtcNow, true, fade));
    }

    void Begin(Animation next)
    {
        animation = next;
        if (!App.AnimationsEnabled && !next.Fade)
        {
            Finish();
            return;
        }
        animationTimer.Start();
        StepAnimation();
    }

    void StepAnimation()
    {
        if (animation is not Animation a)
        {
            animationTimer.Stop();
            return;
        }
        var duration = a.Fade ? TimeSpan.FromMilliseconds(160) : SlideDuration;
        var t = Math.Clamp((DateTime.UtcNow - a.Start) / duration, 0, 1);
        var eased = PanelPlacement.EaseOutCubic(t);
        if (a.Fade)
        {
            root.Opacity = a.Hiding ? 1 - eased : eased;
        }
        else
        {
            var frame = new Rect(
                a.From.X + (a.To.X - a.From.X) * eased,
                a.From.Y + (a.To.Y - a.From.Y) * eased,
                a.To.Width, a.To.Height).Integral();
            Move(frame);
        }
        if (t >= 1) Finish();
    }

    void Finish()
    {
        var a = animation;
        animation = null;
        animationTimer.Stop();
        if (a == null) return;
        root.Opacity = 1;
        if (a.Hiding)
        {
            if (state.IsPanelPresented) return;
            shown = false;
            currentFrame = null;
            ShellActions.Hide(WindowHandle);
            UpdateHandle();
            return;
        }
        Fit();
    }
}
