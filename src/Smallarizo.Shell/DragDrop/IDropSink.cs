namespace Smallarizo.Shell;

public interface IDropSink
{
    bool DragEntered(DragContent content);

    void DragLeft();

    bool Dropped(DragContent content);
}
