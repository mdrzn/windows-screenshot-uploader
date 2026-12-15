using static ScreenshotUploader.TrayApp;
namespace ScreenshotUploader;

static class SendTo
{
    public static void Toggle(Form owner)
    {
        if (Store.Demo) return;
        try
        {
            var link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "Screenshot Uploader.lnk");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic shortcut = shell.CreateShortcut(link);
            if (File.Exists(link))
            {
                if (!string.Equals(shortcut.TargetPath, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    throw new IOException(T("Another shortcut already exists", "Esiste già un altro collegamento"));
                if (MessageBox.Show(owner, T("Remove from Send to?", "Rimuovere da Invia a?"), owner.Text, MessageBoxButtons.YesNo) == DialogResult.Yes) File.Delete(link);
            }
            else
            {
                shortcut.TargetPath = Application.ExecutablePath;
                shortcut.Save();
                MessageBox.Show(owner, T("Added to Send to", "Aggiunto a Invia a"));
            }
        }
        catch (Exception e) { MessageBox.Show(owner, e.Message); }
    }
}
