using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>The user names a file in Windows' own file dialog, owned by the app's window.</summary>
public sealed class DialogFileNaming(Func<IWin32Window> owner) : IFileNaming
{
    public string? NameFileToRead()
    {
        var extension = SettingsExportFile.Extension;
        using var dialog = new OpenFileDialog
        {
            Title = "Import everything saved",
            Filter = $"TranslationPortal settings (*{extension})|*{extension}|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
            RestoreDirectory = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        return dialog.ShowDialog(owner()) == DialogResult.OK ? dialog.FileName : null;
    }

    public string? NameFileToWrite(string suggestedName)
    {
        var extension = Path.GetExtension(suggestedName);
        using var dialog = new SaveFileDialog
        {
            Title = "Export everything saved",
            FileName = suggestedName,
            Filter = $"TranslationPortal settings (*{extension})|*{extension}|All files (*.*)|*.*",
            DefaultExt = extension.TrimStart('.'),
            AddExtension = true,
            OverwritePrompt = true,
            // The dialog would otherwise try creating the file named; only Settings opens it, and it refuses its own files (R5).
            CheckWriteAccess = false,
            RestoreDirectory = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        return dialog.ShowDialog(owner()) == DialogResult.OK ? dialog.FileName : null;
    }
}
