using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace MdReaderApp;

public class FileTreeNode : INotifyPropertyChanged
{
    private bool _isExpanded;
    private bool _isSelected;
    private bool _isVisible = true;

    public string Name { get; set; } = "";
    public string FullPath { get; set; } = "";
    public bool IsDirectory { get; set; }
    public FileTreeNode? Parent { get; set; }
    public ObservableCollection<FileTreeNode> Children { get; set; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Icon));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible != value)
            {
                _isVisible = value;
                OnPropertyChanged();
            }
        }
    }

    public string Icon
    {
        get
        {
            if (IsDirectory)
            {
                return IsExpanded ? "📂" : "📁";
            }
            if (FullPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                FullPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase))
            {
                return "📄";
            }
            return "📝";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public void ExpandAncestors()
    {
        Parent?.ExpandAncestors();
        IsExpanded = true;
    }
}
