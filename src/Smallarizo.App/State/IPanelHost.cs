namespace Smallarizo.App;

public interface IPanelHost
{
    nint WindowHandle { get; }

    void PrepareForShow();

    void Sync(bool visible, bool wasVisible);

    void ResultShown(TimeSpan timeout);

    void DropReceived();

    void DragOutStarted();

    void DragOutEnded();
}
