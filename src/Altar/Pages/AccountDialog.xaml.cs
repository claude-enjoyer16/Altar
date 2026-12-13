using System.IO;
using System.Windows;
using System.Windows.Media;
using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class AccountDialog : Window
{
    private readonly Account _account;
    private string? _readFrom;

    private AccountDialog(Account account, bool isNew)
    {
        InitializeComponent();
        _account = account;
        Heading.Text = isNew ? "Add Account" : "Edit Account";
        ReadRow.Visibility = isNew ? Visibility.Visible : Visibility.Collapsed;
        DisplayName.Text = account.DisplayName;
        CharacterId.Text = account.CharacterId;
        SessionId.Text = account.SessionId;
        AccessToken.Text = account.AccessToken;
        RefreshToken.Text = account.RefreshToken;
        Loaded += (_, _) => DisplayName.Focus();
    }

    public static bool Show(Window? owner, Account account, bool isNew) =>
        new AccountDialog(account, isNew) { Owner = owner }.ShowDialog() == true;

    private void ReadFile_Click(object sender, RoutedEventArgs e)
    {
        var path = CredentialsFile.DefaultPath;
        if (!File.Exists(path))
        {
            Note($"No credentials file at {path}. RuneLite writes it when it runs with the --insecure-write-credentials client argument.", "Danger");
            return;
        }
        Account read;
        try { read = CredentialsFile.Read(path); }
        catch (Exception ex)
        {
            Note($"Couldn't read {path}: {ex.Message}", "Danger");
            return;
        }

        DisplayName.Text = read.DisplayName;
        CharacterId.Text = read.CharacterId;
        SessionId.Text = read.SessionId;
        AccessToken.Text = read.AccessToken;
        RefreshToken.Text = read.RefreshToken;
        _readFrom = path;
        Error.Visibility = Visibility.Collapsed;
        AltarLog.Info($"Read account '{read.DisplayName}' from {CredentialsFile.FileName}");

        var written = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm");
        var missing = CredentialsFile.MissingRequired(read);
        var existing = App.Instance.Data.Accounts.FirstOrDefault(a =>
            read.CharacterId.Length > 0 && a.CharacterId == read.CharacterId);
        if (missing.Count > 0)
            Note($"Read {CredentialsFile.FileName} (written {written}), but it has no {string.Join(", ", missing)}.", "Danger");
        else if (existing != null)
            Note($"Read {CredentialsFile.FileName} (written {written}). This character is already in Altar as {existing.DisplayName}.", "Warning");
        else
            Note($"Read {CredentialsFile.FileName} (written {written}).", "FgMuted");
    }

    private void Note(string text, string brush)
    {
        ReadNote.Text = text;
        ReadNote.Foreground = brush == "Warning" ? new SolidColorBrush(Color.FromRgb(0xF0, 0xB2, 0x32)) : (Brush)FindResource(brush);
        ReadNote.Visibility = Visibility.Visible;
    }

    private void OfferDeleteFile()
    {
        if (_readFrom is not { } path || !File.Exists(path)) return;
        if (MessageBox.Show(this,
                $"Delete {path}?\n\nIt holds this account's session in plain text. RuneLite writes it again the next time it runs with --insecure-write-credentials.",
                "Delete credentials file", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) != MessageBoxResult.Yes)
            return;
        try
        {
            File.Delete(path);
            AltarLog.Info($"Deleted {CredentialsFile.FileName} after reading it");
        }
        catch (Exception ex)
        {
            AltarLog.Error($"Couldn't delete {CredentialsFile.FileName}: {ex.Message}");
            MessageBox.Show(this, $"Couldn't delete it: {ex.Message}", "Delete credentials file", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var draft = new Account
        {
            DisplayName = DisplayName.Text.Trim(),
            CharacterId = CharacterId.Text.Trim(),
            SessionId = SessionId.Text.Trim(),
        };
        if (!draft.HasRequiredValues)
        {
            Error.Text = "Display name, character ID and session ID are required.";
            Error.Visibility = Visibility.Visible;
            return;
        }

        _account.DisplayName = draft.DisplayName;
        _account.CharacterId = draft.CharacterId;
        _account.SessionId = draft.SessionId;
        _account.AccessToken = AccessToken.Text.Trim();
        _account.RefreshToken = RefreshToken.Text.Trim();
        OfferDeleteFile();
        DialogResult = true;
    }
}
