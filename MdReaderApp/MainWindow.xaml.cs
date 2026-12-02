using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace MdReaderApp;

public record MarkdownFileInfo(string Name, string FullPath);

public partial class MainWindow : Window
{
    private string? _currentFilePath;
    private string? _currentFolderPath;
    private bool _isDarkMode = false;
    private bool _isWebViewReady = false;
    private readonly ObservableCollection<FileTreeNode> _rootNodes = new();
    private double _zoomFactor = 1.0;
    private readonly AppSettings _settings;
    private FileSystemWatcher? _folderWatcher;
    private System.Windows.Threading.DispatcherTimer? _watcherDebounceTimer;

    // Lyric Display state
    private bool _isLyricMode = false;
    private bool _isRawMode = false;
    private LyricDocument? _currentLyricDoc;
    private bool _isLyricDirty = false;
    private bool _suppressLyricEvents = false;
    private bool _isSyncingScroll = false;
    private List<LyricDocument> _allLyricDocs = new();

    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", "bin", "obj", "node_modules"
    };

    public MainWindow(string? initialFile = null)
    {
        InitializeComponent();

        _settings = SettingsManager.Load();
        _isDarkMode = _settings.IsDarkMode;
        _currentFilePath = initialFile;

        // Apply saved theme state to UI text
        UpdateThemeUi();
        ApplyLyricTheme();
        RefreshLyricHistoryList();

        Loaded += MainWindow_Loaded;
    }

    private void UpdateThemeUi()
    {
        if (_isDarkMode)
        {
            txtThemeIcon.Text = "☀️";
            txtThemeName.Text = "Sáng";
        }
        else
        {
            txtThemeIcon.Text = "🌙";
            txtThemeName.Text = "Tối";
        }
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            string userDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MdReaderApp", "WebView2Data");
            Directory.CreateDirectory(userDataFolder);
            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await webView.EnsureCoreWebView2Async(env);
            _isWebViewReady = true;

            // Handle link navigation
            webView.CoreWebView2.NavigationStarting += CoreWebView2_NavigationStarting;

            // Check if opened with command line arg
            if (!string.IsNullOrEmpty(_currentFilePath))
            {
                if (File.Exists(_currentFilePath))
                {
                    OpenFile(_currentFilePath);
                    return;
                }
                else if (Directory.Exists(_currentFilePath))
                {
                    LoadFolderFiles(_currentFilePath, true);
                    return;
                }
            }

            // Otherwise, automatically restore last opened folder first, then last opened file
            if (!string.IsNullOrEmpty(_settings.LastOpenedFolder) && Directory.Exists(_settings.LastOpenedFolder))
            {
                LoadFolderFiles(_settings.LastOpenedFolder, openFirst: false);

                if (!string.IsNullOrEmpty(_settings.LastOpenedFile) && File.Exists(_settings.LastOpenedFile))
                {
                    OpenFile(_settings.LastOpenedFile);
                }
                else
                {
                    var firstMd = FindFirstMarkdownFileInRoots(_rootNodes);
                    if (firstMd != null)
                    {
                        OpenFile(firstMd.FullPath);
                    }
                }
            }
            else if (!string.IsNullOrEmpty(_settings.LastOpenedFile) && File.Exists(_settings.LastOpenedFile))
            {
                OpenFile(_settings.LastOpenedFile);
            }
            else
            {
                DisplayEmptyState();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Lỗi khởi tạo WebView2: {ex.Message}\nVui lòng đảm bảo máy tính đã cài đặt Microsoft Edge WebView2 Runtime.",
                            "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CoreWebView2_NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Uri) || e.Uri.StartsWith("about:blank") || e.Uri.StartsWith("data:"))
        {
            return;
        }

        // If clicking external website link (http/https), open in system default browser
        if (e.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true;
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể mở liên kết: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }

        // If clicking local relative file link (e.g. [Bài 2](Bai-02.md))
        if (e.Uri.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var uri = new Uri(e.Uri);
                string localPath = uri.LocalPath;
                if (File.Exists(localPath) && (localPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || localPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)))
                {
                    e.Cancel = true;
                    OpenFile(localPath);
                }
            }
            catch
            {
                // Let webview handle normally
            }
        }
    }

    public void OpenFile(string filePath)
    {
        if (!File.Exists(filePath)) return;

        try
        {
            if (_isLyricMode)
            {
                ExitLyricMode(showLessonsSidebar: false);
            }

            _currentFilePath = Path.GetFullPath(filePath);

            // Check if file is inside currently opened folder
            bool isInsideCurrentFolder = false;
            if (!string.IsNullOrEmpty(_currentFolderPath))
            {
                string normFolder = _currentFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (_currentFilePath.StartsWith(normFolder, StringComparison.OrdinalIgnoreCase))
                {
                    isInsideCurrentFolder = true;
                }
            }

            // Only reload folder tree if this file is outside the current folder tree!
            if (!isInsideCurrentFolder)
            {
                string fileFolder = Path.GetDirectoryName(_currentFilePath)!;
                LoadFolderFiles(fileFolder, false);
            }

            // Save last opened file
            _settings.LastOpenedFile = _currentFilePath;
            SettingsManager.Save(_settings);

            // Select & highlight this file in tree, auto expand all parent folders
            var matched = FindNodeByPath(_rootNodes, _currentFilePath);
            if (matched != null)
            {
                matched.ExpandAncestors();
                matched.IsSelected = true;
            }

            RenderCurrentFile();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể mở file: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RenderCurrentFile()
    {
        if (string.IsNullOrEmpty(_currentFilePath) || !File.Exists(_currentFilePath)) return;

        try
        {
            string content = File.ReadAllText(_currentFilePath, Encoding.UTF8);
            txtRawMarkdown.Text = content;

            string baseDir = Path.GetDirectoryName(_currentFilePath) ?? "";
            string html = MarkdownRenderer.RenderToHtml(content, baseDir, _isDarkMode);

            if (_isWebViewReady)
            {
                webView.NavigateToString(html);
            }

            // Update UI status
            var fileInfo = new FileInfo(_currentFilePath);
            int lineCount = content.Split('\n').Length;
            double sizeKb = fileInfo.Length / 1024.0;

            Title = $"{Path.GetFileName(_currentFilePath)} - Markdown Reader";
            lblFilePath.Text = _currentFilePath;
            lblFileInfo.Text = $"{lineCount} dòng • {sizeKb:0.1} KB";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Lỗi hiển thị nội dung: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DisplayEmptyState()
    {
        if (_isWebViewReady)
        {
            string html = MarkdownRenderer.GetEmptyHtml(_isDarkMode);
            webView.NavigateToString(html);
        }
        lblFilePath.Text = "Sẵn sàng. Kéo thả file .md vào đây để xem.";
        lblFileInfo.Text = "";
        Title = "Markdown Reader";
        lblCurrentFolderName.Text = "CHƯA MỞ THƯ MỤC";
        lblCurrentFolderName.ToolTip = null;
    }

    public void LoadFolderFiles(string folderPath, bool openFirst = true)
    {
        if (!Directory.Exists(folderPath)) return;

        _currentFolderPath = Path.GetFullPath(folderPath);
        _rootNodes.Clear();

        try
        {
            // Record to recent folders
            SettingsManager.AddRecentFolder(_settings, _currentFolderPath);

            // Update UI Folder Name
            string folderName = Path.GetFileName(_currentFolderPath);
            if (string.IsNullOrEmpty(folderName)) folderName = _currentFolderPath;
            lblCurrentFolderName.Text = folderName.ToUpper();
            lblCurrentFolderName.ToolTip = _currentFolderPath;

            var rootNode = BuildDirectoryNode(_currentFolderPath, null);
            if (rootNode != null)
            {
                rootNode.IsExpanded = true;
                _rootNodes.Add(rootNode);
            }

            treeFiles.ItemsSource = _rootNodes;
            ApplyFileFilter();

            // Setup real-time file system watcher for changes
            SetupFolderWatcher(_currentFolderPath);

            if (openFirst && rootNode != null)
            {
                var firstMd = FindFirstMarkdownFile(rootNode);
                if (firstMd != null)
                {
                    OpenFile(firstMd.FullPath);
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Lỗi đọc thư mục: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void RefreshDirectoryTree(bool reloadCurrentFileContent = false)
    {
        if (string.IsNullOrEmpty(_currentFolderPath) || !Directory.Exists(_currentFolderPath))
            return;

        try
        {
            // 1. Remember which folders are currently expanded
            var expandedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectExpandedPaths(_rootNodes, expandedPaths);

            // 2. Rebuild directory tree from disk
            _rootNodes.Clear();
            var rootNode = BuildDirectoryNode(_currentFolderPath, null);
            if (rootNode != null)
            {
                rootNode.IsExpanded = true;
                RestoreExpandedPaths(rootNode, expandedPaths);
                _rootNodes.Add(rootNode);
            }

            treeFiles.ItemsSource = _rootNodes;
            ApplyFileFilter();

            // 3. Reselect currently viewed file in tree if it still exists
            if (!string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
            {
                var matched = FindNodeByPath(_rootNodes, _currentFilePath);
                if (matched != null)
                {
                    matched.ExpandAncestors();
                    matched.IsSelected = true;
                }

                if (reloadCurrentFileContent)
                {
                    RenderCurrentFile();
                }
            }
        }
        catch
        {
            // Don't crash if an I/O lock occurs momentarily
        }
    }

    private void CollectExpandedPaths(IEnumerable<FileTreeNode> nodes, HashSet<string> paths)
    {
        foreach (var node in nodes)
        {
            if (node.IsDirectory && node.IsExpanded)
            {
                paths.Add(node.FullPath);
                CollectExpandedPaths(node.Children, paths);
            }
        }
    }

    private void RestoreExpandedPaths(FileTreeNode? node, HashSet<string> paths)
    {
        if (node == null) return;
        if (node.IsDirectory)
        {
            if (paths.Contains(node.FullPath))
            {
                node.IsExpanded = true;
            }
            foreach (var child in node.Children)
            {
                RestoreExpandedPaths(child, paths);
            }
        }
    }

    private void SetupFolderWatcher(string folderPath)
    {
        try
        {
            _folderWatcher?.Dispose();
            _folderWatcher = null;

            if (!Directory.Exists(folderPath)) return;

            if (_watcherDebounceTimer == null)
            {
                _watcherDebounceTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(500)
                };
                _watcherDebounceTimer.Tick += (s, e) =>
                {
                    _watcherDebounceTimer.Stop();
                    RefreshDirectoryTree(reloadCurrentFileContent: false);
                };
            }

            _folderWatcher = new FileSystemWatcher(folderPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
            };

            FileSystemEventHandler onFsChanged = (s, e) =>
            {
                string name = e.Name ?? "";
                if (name.Contains(".git") || name.Contains(".vs") || name.Contains("bin") || name.Contains("obj"))
                    return;

                Dispatcher.BeginInvoke(() =>
                {
                    _watcherDebounceTimer.Stop();
                    _watcherDebounceTimer.Start();
                });
            };

            RenamedEventHandler onFsRenamed = (s, e) =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _watcherDebounceTimer.Stop();
                    _watcherDebounceTimer.Start();
                });
            };

            _folderWatcher.Created += onFsChanged;
            _folderWatcher.Deleted += onFsChanged;
            _folderWatcher.Renamed += onFsRenamed;
            _folderWatcher.EnableRaisingEvents = true;
        }
        catch
        {
            // Ignore if OS does not support watcher for this path
        }
    }

    private FileTreeNode? BuildDirectoryNode(string dirPath, FileTreeNode? parent)
    {
        var dirInfo = new DirectoryInfo(dirPath);
        if (!dirInfo.Exists || IgnoredDirectories.Contains(dirInfo.Name))
            return null;

        var dirNode = new FileTreeNode
        {
            Name = dirInfo.Name,
            FullPath = dirInfo.FullName,
            IsDirectory = true,
            Parent = parent
        };

        try
        {
            // 1. Subdirectories
            var subDirs = dirInfo.GetDirectories()
                .Where(d => !d.Name.Equals(".git", StringComparison.OrdinalIgnoreCase) && !IgnoredDirectories.Contains(d.Name))
                .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase);

            foreach (var subDir in subDirs)
            {
                var childNode = BuildDirectoryNode(subDir.FullName, dirNode);
                if (childNode != null)
                {
                    dirNode.Children.Add(childNode);
                }
            }

            // 2. Files (include all documents and code files like web)
            var files = dirInfo.GetFiles()
                .Where(f => !f.Name.Equals(".gitattributes", StringComparison.OrdinalIgnoreCase) && !f.Name.Equals(".gitignore", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);

            foreach (var file in files)
            {
                var fileNode = new FileTreeNode
                {
                    Name = file.Name,
                    FullPath = file.FullName,
                    IsDirectory = false,
                    Parent = dirNode
                };
                dirNode.Children.Add(fileNode);
            }
        }
        catch (UnauthorizedAccessException)
        {
            // Skip folder if access denied
        }

        return dirNode;
    }

    private FileTreeNode? FindFirstMarkdownFileInRoots(IEnumerable<FileTreeNode> roots)
    {
        foreach (var root in roots)
        {
            var found = FindFirstMarkdownFile(root);
            if (found != null) return found;
        }
        return null;
    }

    private FileTreeNode? FindFirstMarkdownFile(FileTreeNode? node)
    {
        if (node == null) return null;
        if (!node.IsDirectory && (node.FullPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || node.FullPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)))
            return node;

        foreach (var child in node.Children)
        {
            var found = FindFirstMarkdownFile(child);
            if (found != null) return found;
        }

        return null;
    }

    private FileTreeNode? FindNodeByPath(IEnumerable<FileTreeNode> nodes, string path)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.FullPath, path, StringComparison.OrdinalIgnoreCase))
                return node;

            var found = FindNodeByPath(node.Children, path);
            if (found != null)
                return found;
        }
        return null;
    }

    private void ApplyFileFilter()
    {
        string query = txtSearch.Text?.Trim() ?? "";
        btnClearSearch.Visibility = string.IsNullOrEmpty(query) ? Visibility.Collapsed : Visibility.Visible;

        foreach (var root in _rootNodes)
        {
            FilterTreeNode(root, query);
        }
    }

    private bool FilterTreeNode(FileTreeNode node, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            node.IsVisible = true;
            foreach (var child in node.Children)
            {
                FilterTreeNode(child, query);
            }
            return true;
        }

        bool matchesSelf = node.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
        bool anyChildMatches = false;

        foreach (var child in node.Children)
        {
            if (FilterTreeNode(child, query))
            {
                anyChildMatches = true;
            }
        }

        node.IsVisible = matchesSelf || anyChildMatches;
        if (anyChildMatches)
        {
            node.IsExpanded = true;
        }

        return node.IsVisible;
    }

    private void BtnExpandAll_Click(object sender, RoutedEventArgs e)
    {
        SetTreeExpanded(_rootNodes, true);
    }

    private void BtnCollapseAll_Click(object sender, RoutedEventArgs e)
    {
        SetTreeExpanded(_rootNodes, false);
        foreach (var root in _rootNodes)
        {
            root.IsExpanded = true; // Keep root folder open
        }
    }

    private void SetTreeExpanded(IEnumerable<FileTreeNode> nodes, bool isExpanded)
    {
        foreach (var node in nodes)
        {
            if (node.IsDirectory)
            {
                node.IsExpanded = isExpanded;
                SetTreeExpanded(node.Children, isExpanded);
            }
        }
    }

    #region Event Handlers

    private void BtnOpenFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Chọn file Markdown",
            Filter = "Markdown Files (*.md;*.markdown)|*.md;*.markdown|Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
            Multiselect = false
        };

        if (dlg.ShowDialog() == true)
        {
            OpenFile(dlg.FileName);
        }
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Chọn thư mục chứa các bài học Markdown"
        };

        if (dlg.ShowDialog() == true)
        {
            LoadFolderFiles(dlg.FolderName, true);
        }
    }

    private void BtnRecentFolders_Click(object sender, RoutedEventArgs e)
    {
        menuRecentFolders.Items.Clear();

        if (_settings.RecentFolders.Count == 0)
        {
            var emptyItem = new MenuItem
            {
                Header = "(Chưa có thư mục nào)",
                IsEnabled = false
            };
            menuRecentFolders.Items.Add(emptyItem);
        }
        else
        {
            // Header label
            var headerItem = new MenuItem
            {
                Header = "THƯ MỤC ĐÃ MỞ GẦN ĐÂY:",
                FontWeight = FontWeights.Bold,
                IsEnabled = false,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139))
            };
            menuRecentFolders.Items.Add(headerItem);
            menuRecentFolders.Items.Add(new Separator());

            foreach (var folder in _settings.RecentFolders)
            {
                string folderPath = folder;
                string dirName = Path.GetFileName(folderPath);
                if (string.IsNullOrEmpty(dirName)) dirName = folderPath;

                var item = new MenuItem
                {
                    Header = $"📁  {dirName}",
                    ToolTip = folderPath,
                    Padding = new Thickness(8, 6, 16, 6)
                };

                // Highlight if current folder
                if (string.Equals(_currentFolderPath, folderPath, StringComparison.OrdinalIgnoreCase))
                {
                    item.FontWeight = FontWeights.SemiBold;
                    item.Header = $"✔  {dirName}";
                }

                item.Click += (s, args) =>
                {
                    if (Directory.Exists(folderPath))
                    {
                        LoadFolderFiles(folderPath, true);
                    }
                    else
                    {
                        MessageBox.Show($"Thư mục không còn tồn tại:\n{folderPath}", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                        _settings.RecentFolders.Remove(folderPath);
                        SettingsManager.Save(_settings);
                    }
                };

                menuRecentFolders.Items.Add(item);
            }

            menuRecentFolders.Items.Add(new Separator());

            var clearItem = new MenuItem
            {
                Header = "🗑️  Xóa lịch sử thư mục",
                Padding = new Thickness(8, 6, 16, 6)
            };
            clearItem.Click += (s, args) =>
            {
                _settings.RecentFolders.Clear();
                _settings.LastOpenedFolder = null;
                SettingsManager.Save(_settings);
            };
            menuRecentFolders.Items.Add(clearItem);
        }

        // Open context menu right below the button
        if (sender is Button btn)
        {
            menuRecentFolders.PlacementTarget = btn;
            menuRecentFolders.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menuRecentFolders.IsOpen = true;
        }
    }

    private void BtnReload_Click(object sender, RoutedEventArgs e)
    {
        // 1. Reload file markdown đang xem
        if (!string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
        {
            RenderCurrentFile();
        }

        // 2. Reload lại cây thư mục (quét file/folder mới)
        if (!string.IsNullOrEmpty(_currentFolderPath) && Directory.Exists(_currentFolderPath))
        {
            RefreshDirectoryTree(reloadCurrentFileContent: false);
        }
    }

    private void BtnRefreshTree_Click(object sender, RoutedEventArgs e)
    {
        RefreshDirectoryTree(reloadCurrentFileContent: true);
    }

    private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)
    {
        if (colSidebar.Width.Value > 0)
        {
            if (viewHistory.Visibility == Visibility.Visible)
            {
                ShowLessonsView();
            }
            else
            {
                colSidebar.Width = new GridLength(0);
                gridSplitter.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            colSidebar.Width = new GridLength(280);
            gridSplitter.Visibility = Visibility.Visible;
            ShowLessonsView();
        }
    }

    private void BtnToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        _isDarkMode = !_isDarkMode;
        _settings.IsDarkMode = _isDarkMode;
        SettingsManager.Save(_settings);

        UpdateThemeUi();
        ApplyLyricTheme();

        if (!_isLyricMode)
        {
            if (string.IsNullOrEmpty(_currentFilePath))
            {
                DisplayEmptyState();
            }
            else
            {
                RenderCurrentFile();
            }
        }
    }

    private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
    {
        if (!_isLyricMode && !_isWebViewReady) return;
        _zoomFactor = Math.Min(3.0, _zoomFactor + 0.1);
        ApplyZoom();
    }

    private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
    {
        if (!_isLyricMode && !_isWebViewReady) return;
        _zoomFactor = Math.Max(0.4, _zoomFactor - 0.1);
        ApplyZoom();
    }

    private void BtnZoomReset_Click(object sender, RoutedEventArgs e)
    {
        if (!_isLyricMode && !_isWebViewReady) return;
        _zoomFactor = 1.0;
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        if (_isWebViewReady)
        {
            webView.ZoomFactor = _zoomFactor;
        }
        ApplyLyricZoom();
        txtZoomLevel.Text = $"{Math.Round(_zoomFactor * 100)}%";
    }

    private async void BtnPrint_Click(object sender, RoutedEventArgs e)
    {
        if (_isLyricMode || !_isWebViewReady) return;
        try
        {
            await webView.ExecuteScriptAsync("window.print();");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể mở hộp thoại in: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnToggleRaw_Click(object sender, RoutedEventArgs e)
    {
        if (_isLyricMode)
        {
            ExitLyricMode(showLessonsSidebar: false);
        }

        if (txtRawMarkdown.Visibility == Visibility.Visible)
        {
            _isRawMode = false;
            txtRawMarkdown.Visibility = Visibility.Collapsed;
            webView.Visibility = Visibility.Visible;
            txtRawBtn.Text = "Xem Raw";
        }
        else
        {
            _isRawMode = true;
            webView.Visibility = Visibility.Collapsed;
            txtRawMarkdown.Visibility = Visibility.Visible;
            txtRawBtn.Text = "Xem Preview";
        }
    }

    private void TreeItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is FileTreeNode node)
        {
            if (node.IsDirectory)
            {
                node.IsExpanded = !node.IsExpanded;
            }
            else
            {
                if (File.Exists(node.FullPath))
                {
                    if (node.FullPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                        node.FullPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase) ||
                        node.FullPath.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    {
                        OpenFile(node.FullPath);
                    }
                    else
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo(node.FullPath) { UseShellExecute = true });
                        }
                        catch { }
                    }
                }
            }
            e.Handled = true;
        }
    }

    private void TreeFiles_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is FileTreeNode node && !node.IsDirectory)
        {
            if (File.Exists(node.FullPath) && (node.FullPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || node.FullPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)))
            {
                if (_currentFilePath != node.FullPath)
                {
                    OpenFile(node.FullPath);
                }
            }
        }
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyFileFilter();
    }

    private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
    {
        txtSearch.Text = "";
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                string path = files[0];
                if (Directory.Exists(path))
                {
                    LoadFolderFiles(path, true);
                }
                else if (File.Exists(path))
                {
                    OpenFile(path);
                }
            }
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (_isLyricMode && Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
        {
            SaveCurrentLyric(forceAskName: false);
            e.Handled = true;
        }
        else if (_isLyricMode && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S)
        {
            SaveCurrentLyric(forceAskName: true);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.O)
        {
            BtnOpenFile_Click(sender, e);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.O)
        {
            BtnOpenFolder_Click(sender, e);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.P)
        {
            BtnPrint_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            BtnReload_Click(sender, e);
            e.Handled = true;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isLyricDirty && !ConfirmSaveIfLyricDirty())
        {
            e.Cancel = true;
            return;
        }
        base.OnClosing(e);
    }

    private void BtnHistory_Click(object sender, RoutedEventArgs e)
    {
        // Open sidebar if collapsed
        if (colSidebar.Width.Value == 0)
        {
            colSidebar.Width = new GridLength(280);
            gridSplitter.Visibility = Visibility.Visible;
        }

        // Toggle or switch to history view
        if (viewHistory.Visibility == Visibility.Visible)
        {
            ShowLessonsView();
        }
        else
        {
            ShowHistoryView();
        }
    }

    private void TabBtnLessons_Click(object sender, RoutedEventArgs e)
    {
        ShowLessonsView();
    }

    private void TabBtnHistory_Click(object sender, RoutedEventArgs e)
    {
        ShowHistoryView();
    }

    private void TabBtnLyrics_Click(object sender, RoutedEventArgs e)
    {
        ShowLyricHistoryView();
        if (!_isLyricMode)
        {
            EnterLyricMode(showLyricSidebar: false);
        }
    }

    private void SetSidebarActiveTab(Button activeTab)
    {
        var activeBg = new SolidColorBrush(Colors.White);
        var activeFg = new SolidColorBrush(Color.FromRgb(30, 41, 59));
        var inactiveFg = new SolidColorBrush(Color.FromRgb(100, 116, 139));

        foreach (var tab in new[] { tabBtnLessons, tabBtnHistory, tabBtnLyrics })
        {
            bool isActive = ReferenceEquals(tab, activeTab);
            tab.Background = isActive ? activeBg : Brushes.Transparent;
            tab.Foreground = isActive ? activeFg : inactiveFg;
            tab.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void ShowLessonsView()
    {
        viewHistory.Visibility = Visibility.Collapsed;
        viewLyricHistory.Visibility = Visibility.Collapsed;
        viewLessons.Visibility = Visibility.Visible;
        SetSidebarActiveTab(tabBtnLessons);
    }

    private void ShowHistoryView()
    {
        viewLessons.Visibility = Visibility.Collapsed;
        viewLyricHistory.Visibility = Visibility.Collapsed;
        viewHistory.Visibility = Visibility.Visible;
        SetSidebarActiveTab(tabBtnHistory);

        RefreshHistoryList();
    }

    private void ShowLyricHistoryView()
    {
        viewLessons.Visibility = Visibility.Collapsed;
        viewHistory.Visibility = Visibility.Collapsed;
        viewLyricHistory.Visibility = Visibility.Visible;
        SetSidebarActiveTab(tabBtnLyrics);

        RefreshLyricHistoryList();
    }

    private void RefreshHistoryList()
    {
        var historyItems = _settings.RecentFolders
            .Where(Directory.Exists)
            .Select(f =>
            {
                string dirName = Path.GetFileName(f);
                if (string.IsNullOrEmpty(dirName)) dirName = f;
                return new MarkdownFileInfo(dirName, f);
            })
            .ToList();

        lstHistoryFolders.ItemsSource = historyItems;
    }

    private void LstHistoryFolders_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (lstHistoryFolders.SelectedItem is MarkdownFileInfo selected)
        {
            lstHistoryFolders.SelectedItem = null; // Reset selection so can re-click
            if (Directory.Exists(selected.FullPath))
            {
                LoadFolderFiles(selected.FullPath, true);
                ShowLessonsView(); // Switch back to lessons view immediately
            }
            else
            {
                MessageBox.Show($"Thư mục không còn tồn tại:\n{selected.FullPath}", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                _settings.RecentFolders.Remove(selected.FullPath);
                SettingsManager.Save(_settings);
                RefreshHistoryList();
            }
        }
    }

    private void BtnRemoveHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string path)
        {
            _settings.RecentFolders.RemoveAll(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
            if (string.Equals(_settings.LastOpenedFolder, path, StringComparison.OrdinalIgnoreCase))
            {
                _settings.LastOpenedFolder = null;
            }
            SettingsManager.Save(_settings);
            RefreshHistoryList();
            e.Handled = true;
        }
    }

    private void BtnClearAllHistory_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show("Bạn có chắc chắn muốn xóa toàn bộ lịch sử các thư mục đã mở?", "Xác nhận", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            _settings.RecentFolders.Clear();
            _settings.LastOpenedFolder = null;
            SettingsManager.Save(_settings);
            RefreshHistoryList();
        }
    }

    #endregion

    #region Lyric Display & History

    private void BtnLyricMode_Click(object sender, RoutedEventArgs e)
    {
        if (_isLyricMode)
        {
            ExitLyricMode(showLessonsSidebar: true);
        }
        else
        {
            EnterLyricMode(showLyricSidebar: true);
        }
    }

    private void BtnExitLyricMode_Click(object sender, RoutedEventArgs e)
    {
        ExitLyricMode(showLessonsSidebar: true);
    }

    private void EnterLyricMode(bool showLyricSidebar = true)
    {
        _isLyricMode = true;

        webView.Visibility = Visibility.Collapsed;
        txtRawMarkdown.Visibility = Visibility.Collapsed;
        lyricViewPanel.Visibility = Visibility.Visible;

        // Highlight toolbar button
        btnLyricMode.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
        btnLyricMode.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
        btnLyricMode.Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216));

        ApplyLyricTheme();
        ApplyLyricZoom();
        UpdateLyricHeaderUi();
        UpdateLyricPlaceholdersAndCounts();

        if (showLyricSidebar)
        {
            if (colSidebar.Width.Value == 0)
            {
                colSidebar.Width = new GridLength(280);
                gridSplitter.Visibility = Visibility.Visible;
            }
            ShowLyricHistoryView();
        }
    }

    private void ExitLyricMode(bool showLessonsSidebar = false)
    {
        _isLyricMode = false;

        lyricViewPanel.Visibility = Visibility.Collapsed;
        if (_isRawMode)
        {
            txtRawMarkdown.Visibility = Visibility.Visible;
            webView.Visibility = Visibility.Collapsed;
        }
        else
        {
            txtRawMarkdown.Visibility = Visibility.Collapsed;
            webView.Visibility = Visibility.Visible;
        }

        // Reset toolbar button style
        btnLyricMode.ClearValue(Button.BackgroundProperty);
        btnLyricMode.ClearValue(Button.BorderBrushProperty);
        btnLyricMode.ClearValue(Button.ForegroundProperty);

        if (showLessonsSidebar)
        {
            ShowLessonsView();
        }

        // Restore Markdown window title & status bar
        if (!string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
        {
            RenderCurrentFile();
        }
        else
        {
            DisplayEmptyState();
        }
    }

    private void ApplyLyricTheme()
    {
        if (_isDarkMode)
        {
            lyricViewPanel.Background = new SolidColorBrush(Color.FromRgb(13, 17, 23));
            lyricHeaderBar.Background = new SolidColorBrush(Color.FromRgb(22, 27, 34));
            lyricHeaderBar.BorderBrush = new SolidColorBrush(Color.FromRgb(48, 54, 61));
            lblLyricDocTitle.Foreground = new SolidColorBrush(Color.FromRgb(230, 237, 243));
            chkSyncScroll.Foreground = new SolidColorBrush(Color.FromRgb(139, 148, 158));

            var cardBg = new SolidColorBrush(Color.FromRgb(22, 27, 34));
            var cardBorder = new SolidColorBrush(Color.FromRgb(48, 54, 61));
            var textFg = new SolidColorBrush(Color.FromRgb(230, 237, 243));
            var caretBrush = new SolidColorBrush(Color.FromRgb(230, 237, 243));

            borderLyricCol1.Background = cardBg;
            borderLyricCol1.BorderBrush = cardBorder;
            borderLyricCol2.Background = cardBg;
            borderLyricCol2.BorderBrush = cardBorder;
            borderLyricCol3.Background = cardBg;
            borderLyricCol3.BorderBrush = cardBorder;

            headerLyricCol1.Background = new SolidColorBrush(Color.FromRgb(23, 37, 66));
            headerLyricCol1.BorderBrush = cardBorder;
            lblHeaderCol1.Foreground = new SolidColorBrush(Color.FromRgb(147, 197, 253));

            headerLyricCol2.Background = new SolidColorBrush(Color.FromRgb(16, 46, 38));
            headerLyricCol2.BorderBrush = cardBorder;
            lblHeaderCol2.Foreground = new SolidColorBrush(Color.FromRgb(110, 231, 183));

            headerLyricCol3.Background = new SolidColorBrush(Color.FromRgb(58, 22, 34));
            headerLyricCol3.BorderBrush = cardBorder;
            lblHeaderCol3.Foreground = new SolidColorBrush(Color.FromRgb(253, 164, 175));

            txtLyricOriginal.Foreground = textFg;
            txtLyricOriginal.CaretBrush = caretBrush;
            txtLyricTranslate.Foreground = textFg;
            txtLyricTranslate.CaretBrush = caretBrush;
            txtLyricVietnamese.Foreground = textFg;
            txtLyricVietnamese.CaretBrush = caretBrush;
        }
        else
        {
            lyricViewPanel.Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
            lyricHeaderBar.Background = Brushes.White;
            lyricHeaderBar.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            lblLyricDocTitle.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
            chkSyncScroll.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));

            var cardBg = Brushes.White;
            var cardBorder = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            var textFg = new SolidColorBrush(Color.FromRgb(15, 23, 42));
            var caretBrush = new SolidColorBrush(Color.FromRgb(15, 23, 42));

            borderLyricCol1.Background = cardBg;
            borderLyricCol1.BorderBrush = cardBorder;
            borderLyricCol2.Background = cardBg;
            borderLyricCol2.BorderBrush = cardBorder;
            borderLyricCol3.Background = cardBg;
            borderLyricCol3.BorderBrush = cardBorder;

            headerLyricCol1.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
            headerLyricCol1.BorderBrush = new SolidColorBrush(Color.FromRgb(219, 234, 254));
            lblHeaderCol1.Foreground = new SolidColorBrush(Color.FromRgb(30, 58, 138));

            headerLyricCol2.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
            headerLyricCol2.BorderBrush = new SolidColorBrush(Color.FromRgb(209, 250, 229));
            lblHeaderCol2.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));

            headerLyricCol3.Background = new SolidColorBrush(Color.FromRgb(255, 241, 242));
            headerLyricCol3.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 228, 230));
            lblHeaderCol3.Foreground = new SolidColorBrush(Color.FromRgb(136, 19, 55));

            txtLyricOriginal.Foreground = textFg;
            txtLyricOriginal.CaretBrush = caretBrush;
            txtLyricTranslate.Foreground = textFg;
            txtLyricTranslate.CaretBrush = caretBrush;
            txtLyricVietnamese.Foreground = textFg;
            txtLyricVietnamese.CaretBrush = caretBrush;
        }
    }

    private void ApplyLyricZoom()
    {
        double fontSize = Math.Clamp(Math.Round(15.0 * _zoomFactor, 1), 10.0, 36.0);
        txtLyricOriginal.FontSize = fontSize;
        txtLyricTranslate.FontSize = fontSize;
        txtLyricVietnamese.FontSize = fontSize;
    }

    private void UpdateLyricHeaderUi()
    {
        string docTitle = _currentLyricDoc != null && !string.IsNullOrWhiteSpace(_currentLyricDoc.Title)
            ? _currentLyricDoc.Title
            : "Tài liệu Lyric mới";

        lblLyricDocTitle.Text = docTitle;
        lblLyricDocTitle.ToolTip = docTitle;
        badgeLyricUnsaved.Visibility = _isLyricDirty ? Visibility.Visible : Visibility.Collapsed;

        if (_isLyricMode)
        {
            string dirtyPrefix = _isLyricDirty ? "* " : "";
            Title = $"{dirtyPrefix}🎵 {docTitle} - Markdown Reader";
            lblFilePath.Text = _currentLyricDoc != null
                ? $"Lyric đã lưu: \"{_currentLyricDoc.Title}\" • Cập nhật: {_currentLyricDoc.UpdatedAtDisplay}"
                : "Chế độ Lyric • Nhập nội dung và bấm 💾 Lưu (Ctrl+S) để đặt tên và lưu vào lịch sử.";
            UpdateLyricStatusSummary();
        }
    }

    private void UpdateLyricStatusSummary()
    {
        int origLines = CountLines(txtLyricOriginal.Text);
        int transLines = CountLines(txtLyricTranslate.Text);
        int viLines = CountLines(txtLyricVietnamese.Text);
        lblFileInfo.Text = $"CN/EN: {origLines} • Translate: {transLines} • VI: {viLines} dòng";
    }

    private void UpdateLyricPlaceholdersAndCounts()
    {
        placeholderOriginal.Visibility = string.IsNullOrEmpty(txtLyricOriginal.Text) ? Visibility.Visible : Visibility.Collapsed;
        placeholderTranslate.Visibility = string.IsNullOrEmpty(txtLyricTranslate.Text) ? Visibility.Visible : Visibility.Collapsed;
        placeholderVietnamese.Visibility = string.IsNullOrEmpty(txtLyricVietnamese.Text) ? Visibility.Visible : Visibility.Collapsed;

        lblOriginalLines.Text = $"{CountLines(txtLyricOriginal.Text)} dòng";
        lblTranslateLines.Text = $"{CountLines(txtLyricTranslate.Text)} dòng";
        lblVietnameseLines.Text = $"{CountLines(txtLyricVietnamese.Text)} dòng";

        if (_isLyricMode)
        {
            UpdateLyricStatusSummary();
        }
    }

    private static int CountLines(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int count = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') count++;
        }
        return count;
    }

    private bool HasAnyLyricText()
    {
        return !string.IsNullOrWhiteSpace(txtLyricOriginal.Text)
            || !string.IsNullOrWhiteSpace(txtLyricTranslate.Text)
            || !string.IsNullOrWhiteSpace(txtLyricVietnamese.Text);
    }

    private void LyricTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateLyricPlaceholdersAndCounts();

        if (_suppressLyricEvents) return;

        bool wasDirty = _isLyricDirty;
        _isLyricDirty = _currentLyricDoc != null
            ? (txtLyricOriginal.Text != _currentLyricDoc.OriginalLyric
               || txtLyricTranslate.Text != _currentLyricDoc.TranslateLyric
               || txtLyricVietnamese.Text != _currentLyricDoc.VietnameseLyric)
            : HasAnyLyricText();

        if (wasDirty != _isLyricDirty)
        {
            UpdateLyricHeaderUi();
        }
    }

    private void LyricTextBox_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_isSyncingScroll || chkSyncScroll.IsChecked != true) return;
        if (Math.Abs(e.VerticalChange) < 0.01) return;
        if (e.OriginalSource is not ScrollViewer sourceViewer) return;

        _isSyncingScroll = true;
        try
        {
            double ratio = sourceViewer.ScrollableHeight > 0
                ? sourceViewer.VerticalOffset / sourceViewer.ScrollableHeight
                : 0;

            foreach (var tb in new[] { txtLyricOriginal, txtLyricTranslate, txtLyricVietnamese })
            {
                if (ReferenceEquals(tb, sender)) continue;
                var targetViewer = FindVisualChild<ScrollViewer>(tb);
                if (targetViewer != null && targetViewer.ScrollableHeight > 0)
                {
                    targetViewer.ScrollToVerticalOffset(ratio * targetViewer.ScrollableHeight);
                }
            }
        }
        finally
        {
            _isSyncingScroll = false;
        }
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T matched) return matched;
            var nested = FindVisualChild<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private void BtnLyricSave_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentLyric(forceAskName: false);
    }

    private void BtnLyricSaveAs_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentLyric(forceAskName: true);
    }

    private bool SaveCurrentLyric(bool forceAskName)
    {
        if (!HasAnyLyricText())
        {
            MessageBox.Show("Vui lòng nhập nội dung vào ít nhất một khung lyric trước khi lưu.",
                            "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        if (_currentLyricDoc == null || forceAskName)
        {
            string suggestedName = _currentLyricDoc?.Title ?? GetSuggestedLyricTitle();
            var dialog = new SaveLyricDialog(
                initialName: suggestedName,
                dialogTitle: forceAskName ? "Lưu tài liệu Lyric với tên mới" : "Lưu tài liệu Lyric",
                heading: forceAskName ? "📝 Đặt tên cho bản lưu mới" : "🎵 Đặt tên tài liệu Lyric",
                subtitle: "Tên này sẽ hiển thị trong danh sách Lịch sử Lyric để bạn mở lại dễ dàng."
            )
            {
                Owner = this
            };

            if (dialog.ShowDialog() != true)
            {
                return false;
            }

            _currentLyricDoc = new LyricDocument
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = dialog.DocumentName,
                CreatedAt = DateTime.Now
            };
        }

        _currentLyricDoc.OriginalLyric = txtLyricOriginal.Text;
        _currentLyricDoc.TranslateLyric = txtLyricTranslate.Text;
        _currentLyricDoc.VietnameseLyric = txtLyricVietnamese.Text;

        try
        {
            LyricStorageManager.Save(_currentLyricDoc);
            _isLyricDirty = false;
            UpdateLyricHeaderUi();
            RefreshLyricHistoryList();

            lblFilePath.Text = $"✔ Đã lưu tài liệu Lyric \"{_currentLyricDoc.Title}\" lúc {DateTime.Now:HH:mm:ss}";
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể lưu tài liệu Lyric: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private string GetSuggestedLyricTitle()
    {
        string? candidate = txtLyricOriginal.Text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .FirstOrDefault(l => !string.IsNullOrEmpty(l));

        if (string.IsNullOrEmpty(candidate)) return "";
        return candidate.Length > 40 ? candidate[..40].Trim() : candidate;
    }

    private bool ConfirmSaveIfLyricDirty()
    {
        if (!_isLyricDirty) return true;

        var result = MessageBox.Show(
            "Tài liệu Lyric hiện tại có thay đổi chưa lưu.\nBạn có muốn lưu lại trước khi tiếp tục không?",
            "Thay đổi chưa lưu",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            return SaveCurrentLyric(forceAskName: false);
        }
        if (result == MessageBoxResult.No)
        {
            return true;
        }
        return false;
    }

    private void BtnLyricNew_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmSaveIfLyricDirty())
        {
            // Restore previous list selection if user cancelled switching
            bool prevSuppress = _suppressLyricEvents;
            _suppressLyricEvents = true;
            try
            {
                if (_currentLyricDoc == null)
                {
                    lstLyricHistory.SelectedItem = null;
                }
                else
                {
                    HighlightCurrentLyricInHistory();
                }
            }
            finally
            {
                _suppressLyricEvents = prevSuppress;
            }
            return;
        }

        _suppressLyricEvents = true;
        try
        {
            _currentLyricDoc = null;
            _isLyricDirty = false;
            txtLyricOriginal.Text = "";
            txtLyricTranslate.Text = "";
            txtLyricVietnamese.Text = "";
            lstLyricHistory.SelectedItem = null;
        }
        finally
        {
            _suppressLyricEvents = false;
        }

        EnterLyricMode(showLyricSidebar: true);
        txtLyricOriginal.Focus();
    }

    private void LoadLyricDocument(LyricDocument doc)
    {
        if (_currentLyricDoc != null && string.Equals(_currentLyricDoc.Id, doc.Id, StringComparison.OrdinalIgnoreCase) && !_isLyricDirty)
        {
            if (!_isLyricMode)
            {
                EnterLyricMode(showLyricSidebar: false);
            }
            return;
        }

        if (!ConfirmSaveIfLyricDirty())
        {
            // Restore previous list selection if user cancelled switching
            bool prevSuppress = _suppressLyricEvents;
            _suppressLyricEvents = true;
            try
            {
                if (_currentLyricDoc == null)
                {
                    lstLyricHistory.SelectedItem = null;
                }
                else
                {
                    HighlightCurrentLyricInHistory();
                }
            }
            finally
            {
                _suppressLyricEvents = prevSuppress;
            }
            return;
        }

        var loaded = LyricStorageManager.LoadById(doc.Id) ?? doc;

        _suppressLyricEvents = true;
        try
        {
            _currentLyricDoc = loaded;
            _isLyricDirty = false;
            txtLyricOriginal.Text = loaded.OriginalLyric ?? "";
            txtLyricTranslate.Text = loaded.TranslateLyric ?? "";
            txtLyricVietnamese.Text = loaded.VietnameseLyric ?? "";
        }
        finally
        {
            _suppressLyricEvents = false;
        }

        EnterLyricMode(showLyricSidebar: false);
        HighlightCurrentLyricInHistory();
    }

    private void RefreshLyricHistoryList()
    {
        _allLyricDocs = LyricStorageManager.LoadAll();
        ApplyLyricHistoryFilter();
    }

    private void ApplyLyricHistoryFilter()
    {
        string query = txtLyricSearch.Text?.Trim() ?? "";
        btnClearLyricSearch.Visibility = string.IsNullOrEmpty(query) ? Visibility.Collapsed : Visibility.Visible;

        var filtered = string.IsNullOrWhiteSpace(query)
            ? _allLyricDocs
            : _allLyricDocs.Where(d =>
                d.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                d.OriginalLyric.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                d.TranslateLyric.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                d.VietnameseLyric.Contains(query, StringComparison.OrdinalIgnoreCase))
              .ToList();

        _suppressLyricEvents = true;
        try
        {
            lstLyricHistory.ItemsSource = filtered;
            lblLyricHistoryHeader.Text = $"LỊCH SỬ LYRIC ({_allLyricDocs.Count})";
            lblLyricHistoryEmpty.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            lblLyricHistoryEmpty.Text = _allLyricDocs.Count == 0
                ? "Chưa có tài liệu Lyric nào được lưu.\nNhập lyric và bấm 💾 Lưu để thêm vào danh sách lịch sử."
                : $"Không tìm thấy tài liệu Lyric nào khớp với \"{query}\".";

            HighlightCurrentLyricInHistory();
        }
        finally
        {
            _suppressLyricEvents = false;
        }
    }

    private void HighlightCurrentLyricInHistory()
    {
        if (_currentLyricDoc == null || lstLyricHistory.ItemsSource is not IEnumerable<LyricDocument> items)
            return;

        var match = items.FirstOrDefault(d => string.Equals(d.Id, _currentLyricDoc.Id, StringComparison.OrdinalIgnoreCase));
        if (match != null && !ReferenceEquals(lstLyricHistory.SelectedItem, match))
        {
            bool prevSuppress = _suppressLyricEvents;
            _suppressLyricEvents = true;
            try
            {
                lstLyricHistory.SelectedItem = match;
            }
            finally
            {
                _suppressLyricEvents = prevSuppress;
            }
        }
    }

    private void TxtLyricSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyLyricHistoryFilter();
    }

    private void BtnClearLyricSearch_Click(object sender, RoutedEventArgs e)
    {
        txtLyricSearch.Text = "";
    }

    private void LstLyricHistory_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressLyricEvents) return;
        if (lstLyricHistory.SelectedItem is LyricDocument selected)
        {
            LoadLyricDocument(selected);
        }
    }

    private void BtnRenameLyricItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button btn || btn.Tag is not string id) return;

        var doc = LyricStorageManager.LoadById(id)
               ?? _allLyricDocs.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
        if (doc == null) return;

        var dialog = new SaveLyricDialog(
            initialName: doc.Title,
            dialogTitle: "Đổi tên tài liệu Lyric",
            heading: "✏️ Đổi tên tài liệu Lyric",
            subtitle: "Nhập tên mới cho tài liệu Lyric đã lưu.",
            confirmText: "Lưu tên"
        )
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            doc.Title = dialog.DocumentName;
            LyricStorageManager.Save(doc);

            if (_currentLyricDoc != null && string.Equals(_currentLyricDoc.Id, doc.Id, StringComparison.OrdinalIgnoreCase))
            {
                _currentLyricDoc.Title = doc.Title;
                _currentLyricDoc.UpdatedAt = doc.UpdatedAt;
                UpdateLyricHeaderUi();
            }

            RefreshLyricHistoryList();
        }
    }

    private void BtnDeleteLyricItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button btn || btn.Tag is not string id) return;

        var doc = _allLyricDocs.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
        string title = doc?.Title ?? "tài liệu này";

        var result = MessageBox.Show(
            $"Bạn có chắc chắn muốn xóa tài liệu Lyric \"{title}\"?",
            "Xác nhận xóa",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        LyricStorageManager.Delete(id);

        if (_currentLyricDoc != null && string.Equals(_currentLyricDoc.Id, id, StringComparison.OrdinalIgnoreCase))
        {
            _currentLyricDoc = null;
            _isLyricDirty = HasAnyLyricText();
            UpdateLyricHeaderUi();
        }

        RefreshLyricHistoryList();
    }

    private void BtnOpenLyricFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            LyricStorageManager.EnsureInitializedAndMigrated();
            Process.Start(new ProcessStartInfo
            {
                FileName = LyricStorageManager.StorageFolderPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không thể mở thư mục Lyric: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnCopyOriginal_Click(object sender, RoutedEventArgs e) => CopyLyricBox(txtLyricOriginal, "Lyric Chinese / English");
    private void BtnCopyTranslate_Click(object sender, RoutedEventArgs e) => CopyLyricBox(txtLyricTranslate, "Lyric Translate");
    private void BtnCopyVietnamese_Click(object sender, RoutedEventArgs e) => CopyLyricBox(txtLyricVietnamese, "Lyric Vietnamese");

    private void CopyLyricBox(TextBox box, string label)
    {
        if (string.IsNullOrEmpty(box.Text)) return;
        try
        {
            Clipboard.SetText(box.Text);
            lblFilePath.Text = $"📋 Đã sao chép {label} vào Clipboard.";
        }
        catch { }
    }

    private void BtnClearOriginal_Click(object sender, RoutedEventArgs e) => ClearLyricBox(txtLyricOriginal);
    private void BtnClearTranslate_Click(object sender, RoutedEventArgs e) => ClearLyricBox(txtLyricTranslate);
    private void BtnClearVietnamese_Click(object sender, RoutedEventArgs e) => ClearLyricBox(txtLyricVietnamese);

    private static void ClearLyricBox(TextBox box)
    {
        if (string.IsNullOrEmpty(box.Text)) return;
        box.Focus();
        box.SelectAll();
        box.SelectedText = "";
    }

    #endregion
}
