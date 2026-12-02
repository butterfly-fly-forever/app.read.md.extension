using System.Windows;
using System.Windows.Controls;

namespace MdReaderApp;

public partial class SaveLyricDialog : Window
{
    public string DocumentName { get; private set; } = "";

    public SaveLyricDialog(
        string initialName = "",
        string dialogTitle = "Lưu tài liệu Lyric",
        string heading = "🎵 Đặt tên tài liệu Lyric",
        string subtitle = "Nhập tên bài hát hoặc tên tài liệu để lưu vào lịch sử và mở lại sau.",
        string confirmText = "💾 Lưu")
    {
        InitializeComponent();

        Title = dialogTitle;
        lblHeading.Text = heading;
        lblSubtitle.Text = subtitle;
        btnConfirm.Content = confirmText;

        txtDocumentName.Text = initialName;

        Loaded += (_, _) =>
        {
            txtDocumentName.Focus();
            txtDocumentName.SelectAll();
        };
    }

    private void TxtDocumentName_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (lblError.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(txtDocumentName.Text))
        {
            lblError.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        string trimmed = txtDocumentName.Text.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            lblError.Visibility = Visibility.Visible;
            txtDocumentName.Focus();
            return;
        }

        DocumentName = trimmed;
        DialogResult = true;
    }
}
