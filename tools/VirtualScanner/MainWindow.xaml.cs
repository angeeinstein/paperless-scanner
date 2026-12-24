using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

namespace PaperlessVirtualScanner;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<InputFile> files = [];
    private bool loading;

    public MainWindow()
    {
        InitializeComponent();
        FileList.ItemsSource = files;
        UpdateInstallationStatus();
    }

    private void UpdateInstallationStatus()
    {
        bool installed = TwainInstallation.IsInstalled;
        InstallButton.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        SourceStatus.Text = installed ? "64-bit TWAIN source installed" : "One-time setup";
    }

    private async void InstallScanner(object sender, RoutedEventArgs args)
    {
        InstallButton.IsEnabled = false;
        Feedback.Text = "Installing the virtual TWAIN scanner…";
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            start.ArgumentList.Add("--install");
            start.ArgumentList.Add(ScanBatch.PagesPath);
            using var installer = Process.Start(start) ?? throw new InvalidOperationException("The setup could not be started.");
            await installer.WaitForExitAsync();
            Feedback.Text = installer.ExitCode == 0 ? "Virtual TWAIN scanner installed." : "Setup did not finish.";
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            Feedback.Text = error is Win32Exception { NativeErrorCode: 1223 } ? "Setup cancelled." : error.Message;
        }
        finally
        {
            InstallButton.IsEnabled = true;
            UpdateInstallationStatus();
        }
    }

    private void AddFiles(object sender, RoutedEventArgs args)
    {
        if (loading)
            return;
        var picker = new OpenFileDialog
        {
            Filter = "PDF and image files|*.pdf;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff",
            Multiselect = true,
        };
        if (picker.ShowDialog(this) == true)
        {
            foreach (string path in picker.FileNames)
                files.Add(new InputFile(path));
        }
    }

    private void MoveUp(object sender, RoutedEventArgs args) => MoveFile(-1);
    private void MoveDown(object sender, RoutedEventArgs args) => MoveFile(1);

    private void MoveFile(int offset)
    {
        int index = FileList.SelectedIndex;
        int destination = index + offset;
        if (!loading && index >= 0 && destination >= 0 && destination < files.Count)
        {
            files.Move(index, destination);
            FileList.SelectedIndex = destination;
        }
    }

    private void RemoveFile(object sender, RoutedEventArgs args)
    {
        if (!loading && FileList.SelectedItem is InputFile item)
            files.Remove(item);
    }

    private async void LoadScanner(object sender, RoutedEventArgs args)
    {
        if (files.Count == 0)
        {
            Feedback.Text = "Add at least one PDF or image.";
            return;
        }

        loading = true;
        LoadButton.IsEnabled = false;
        Feedback.Text = "Preparing the pages…";
        try
        {
            string[] input = files.Select(file => file.Path).ToArray();
            int angle = Rotation.SelectedIndex * 90;
            bool faded = Faded.IsChecked == true;
            bool lowDetail = LowDetail.IsChecked == true;
            int count = await Task.Run(() => ScanBatch.LoadAsync(input, angle, faded, lowDetail));
            Feedback.Text = $"{count} {(count == 1 ? "page" : "pages")} loaded. Select the TWAIN scanner and press Scan.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidDataException or NotSupportedException or COMException)
        {
            Feedback.Text = error.Message;
        }
        finally
        {
            loading = false;
            LoadButton.IsEnabled = true;
        }
    }

    private sealed record InputFile(string Path)
    {
        public string Name => System.IO.Path.GetFileName(Path);
    }
}
