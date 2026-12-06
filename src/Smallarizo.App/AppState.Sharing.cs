using Smallarizo.Core;
using Smallarizo.Shell;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public bool HasPastedResults => Results.Any(r => PastedSources.Contains(r.SourcePath));

    public void CopyResults()
    {
        var paths = ResultPaths;
        if (paths.Count == 0) return;
        _ = ClipboardService.CopyFilesAsync(paths);
        Log.Write($"copied {paths.Count} files");
    }

    public void Share(nint? owner = null)
    {
        if (ResultPaths.Count == 0) return;
        if (!ShareService.Show(owner ?? OwnerWindow, ResultPaths, () => Send(PanelEventKind.ShareCompleted)))
        {
            ShowNotice(L.T("Sharing is not possible right now – please drag the result out."));
        }
    }

    public void Mail()
    {
        if (ResultPaths.Count == 0) return;
        if (MailSizePolicy.ShouldOfferShrinking(TotalOutputBytes))
        {
            Send(PanelEvent.MailPressed(true));
            return;
        }
        ComposeMail();
    }

    public void ShrinkForMail()
    {
        var sources = Items.Select(i => i.Result?.SourcePath).OfType<string>().ToList();
        if (sources.Count == 0)
        {
            Send(PanelEventKind.MailOfferDismissed);
            return;
        }
        pendingMail = true;
        Cancel();
        Items.Clear();
        Send(PanelEventKind.GoalChosen);
        Start(sources, Goal.Email5MB);
    }

    public async void ComposeMail()
    {
        Send(PanelEventKind.MailOfferDismissed);
        var paths = ResultPaths;
        if (paths.Count == 0) return;
        var outcome = await MapiMail.ComposeAsync(paths, Settings.TrimmedRecipient, OwnerWindow);
        Log.Write("mail: " + outcome);
        switch (outcome)
        {
            case MailOutcome.Composed:
                Notice = null;
                Send(PanelEventKind.MailCompleted);
                break;
            case MailOutcome.Cancelled:
                break;
            case MailOutcome.Unavailable:
                Share();
                break;
            default:
                ShowNotice(L.T("A new email could not be opened – choose your mail app in the share menu or drag the files into an email."));
                Share();
                break;
        }
    }

    async void RunFollowUp()
    {
        if (!followUpMail || Results.Count == 0 || IsProcessing) return;
        followUpMail = false;
        await Task.Delay(350);
        ComposeMail();
    }

    public void DragOutStarted() => PanelHost?.DragOutStarted();

    public void DragOutEnded(bool success)
    {
        PanelHost?.DragOutEnded();
        Log.Write($"drag out ended, success: {success}");
        if (success) Send(PanelEventKind.DragOutSucceeded);
    }

    public void RevealInExplorer()
    {
        var paths = Items.Select(i => i.SavedPath ?? i.Result?.OutputPath).OfType<string>().ToList();
        if (paths.Count == 0) return;
        ShellActions.RevealInExplorer(paths);
        Log.Write($"revealed {paths.Count} files in Explorer");
    }

    public void RequestShare() => ShareRequested?.Invoke();
}
