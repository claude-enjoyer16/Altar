using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar.Pages;

public partial class AccountsPage : UserControl
{
    private static AltarData Data => App.Instance.Data;

    public AccountsPage()
    {
        InitializeComponent();
        Refresh();
    }

    private Account? Selected => List.SelectedItem as Account;

    private void Refresh(Account? select = null)
    {
        List.ItemsSource = null;
        List.ItemsSource = Data.Accounts.ToList();
        List.SelectedItem = select;
        EmptyText.Visibility = Data.Accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        EditButton.IsEnabled = LaunchButton.IsEnabled = DeleteButton.IsEnabled = Selected != null;
        var i = Selected is { } a ? Data.Accounts.IndexOf(a) : -1;
        UpButton.IsEnabled = i > 0;
        DownButton.IsEnabled = i >= 0 && i < Data.Accounts.Count - 1;
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Selected != null) Edit_Click(sender, e);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var account = new Account();
        if (AccountDialog.Show(Window.GetWindow(this), account, isNew: true))
        {
            Data.Accounts.Add(account);
            App.Instance.Save();
            Refresh(account);
        }
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } account) return;
        if (AccountDialog.Show(Window.GetWindow(this), account, isNew: false))
        {
            App.Instance.Save();
            Refresh(account);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } account) return;

        var usedBy = Data.LaunchersUsingAccount(account.Id);
        var message = usedBy.Count == 0
            ? $"Delete {account.DisplayName}?"
            : $"{account.DisplayName} is used in: {string.Join(", ", usedBy.Select(l => l.Name))}.\n\n" +
              "Deleting it leaves an empty slot in each of those launchers. They can't launch until " +
              "each slot is given an account or removed.\n\nDelete anyway?";

        if (MessageBox.Show(Window.GetWindow(this), message, "Delete account", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        Data.DeleteAccount(account.Id);
        App.Instance.Save();
        AltarLog.Info($"Deleted account '{account.DisplayName}'");
        Refresh();
    }

    private void Up_Click(object sender, RoutedEventArgs e) => Move(-1);
    private void Down_Click(object sender, RoutedEventArgs e) => Move(+1);

    private void Move(int delta)
    {
        if (Selected is not { } account || !Data.MoveAccount(account, delta)) return;
        App.Instance.Save();
        Refresh(account);
        List.Focus();
    }

    private void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } account) return;
        try
        {
            ClientLaunch.Start(Data.Settings.RuneLitePath, account, profileName: null, java2DAccelOff: Data.Settings.Java2DAccelerationOff);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Launch failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
