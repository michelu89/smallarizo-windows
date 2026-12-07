using Smallarizo.Shell;

namespace Smallarizo.App;

public sealed partial class AppState
{
    public bool HasPastedResults => Items.Any(i => i.Result != null && i.HasTemporaryOriginal);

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
        if (!ShareService.Show(owner ?? OwnerWindow, ResultPaths, flow.Shared))
        {
            ShowNotice(L.T("Sharing is not possible right now – please drag the result out."));
        }
    }

    public void Mail() => _ = flow.Mail();

    public void ShrinkForMail() => flow.ShrinkForMail();

    public void ComposeMail() => _ = flow.ComposeMail();

    void MailStepped(MailStep step)
    {
        switch (step)
        {
            case MailStep.Composed:
                Notice = null;
                Notify();
                break;
            case MailStep.Cancelled:
                break;
            case MailStep.ShareInstead:
                Share();
                break;
            case MailStep.FailedShareInstead:
                ShowNotice(L.T("A new email could not be opened – choose your mail app in the share menu or drag the files into an email."));
                Share();
                break;
        }
    }

    public void DragOutStarted() => PanelHost?.DragOutStarted();

    public void DragOutEnded(bool success)
    {
        PanelHost?.DragOutEnded();
        Log.Write($"drag out ended, success: {success}");
        if (success) flow.DraggedOut();
    }

    public void RevealInExplorer()
    {
        var paths = Items.Select(i => i.SavedPath ?? i.Result?.OutputPath).OfType<string>().ToList();
        if (paths.Count == 0) return;
        ShellActions.RevealInExplorer(paths);
        Log.Write($"revealed {paths.Count} files in Explorer");
    }
}
