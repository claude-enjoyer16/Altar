using System.Windows;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class AccountDialog : Window
{
    private readonly Account _account;

    private AccountDialog(Account account, bool isNew)
    {
        InitializeComponent();
        _account = account;
        Heading.Text = isNew ? "Add Account" : "Edit Account";
        DisplayName.Text = account.DisplayName;
        CharacterId.Text = account.CharacterId;
        SessionId.Text = account.SessionId;
        AccessToken.Text = account.AccessToken;
        RefreshToken.Text = account.RefreshToken;
        Loaded += (_, _) => DisplayName.Focus();
    }

    public static bool Show(Window? owner, Account account, bool isNew) =>
        new AccountDialog(account, isNew) { Owner = owner }.ShowDialog() == true;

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
        DialogResult = true;
    }
}
