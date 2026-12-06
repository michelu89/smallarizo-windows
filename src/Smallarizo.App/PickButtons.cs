using Microsoft.UI.Xaml;

namespace Smallarizo.App;

public static class PickButtons
{
    public static FrameworkElement Row(Action chooseFiles, Action chooseFolders, string? filesTooltip = null)
    {
        var files = Ui.Button(L.T("Choose files…"), chooseFiles, "", true, filesTooltip, stacked: true);
        var folders = Ui.Button(L.T("Choose folders…"), chooseFolders, "", false, L.T("Choose folders with images or PDFs, then pick a goal"), stacked: true);
        files.MinHeight = 52;
        folders.MinHeight = 52;
        return Ui.EqualColumns(8, files, folders);
    }
}
