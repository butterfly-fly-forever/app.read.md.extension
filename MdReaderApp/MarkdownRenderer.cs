using System;
using System.IO;
using System.Net;
using Markdig;

namespace MdReaderApp;

public static class MarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseEmojiAndSmiley()
        .UseYamlFrontMatter()
        .Build();

    public static string RenderToHtml(string markdownContent, string? baseDirectory = null, bool isDarkMode = false)
    {
        string bodyContent = Markdown.ToHtml(markdownContent, Pipeline);

        string baseTag = "";
        if (!string.IsNullOrEmpty(baseDirectory) && Directory.Exists(baseDirectory))
        {
            string baseUri = new Uri(Path.GetFullPath(baseDirectory) + Path.DirectorySeparatorChar).AbsoluteUri;
            baseTag = $"<base href=\"{WebUtility.HtmlEncode(baseUri)}\">";
        }

        string themeClass = isDarkMode ? "dark" : "light";
        string css = GetGitHubMarkdownCss(isDarkMode);

        return $$"""
<!DOCTYPE html>
<html lang="vi" data-color-mode="{{themeClass}}" data-light-theme="light" data-dark-theme="dark">
<head>
    <meta charset="UTF-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    {{baseTag}}
    <style>
        {{css}}
    </style>
</head>
<body class="markdown-body">
    {{bodyContent}}
</body>
</html>
""";
    }

    public static string GetEmptyHtml(bool isDarkMode = false)
    {
        string bg = isDarkMode ? "#0d1117" : "#f6f8fa";
        string fg = isDarkMode ? "#8b949e" : "#57606a";
        string cardBg = isDarkMode ? "#161b22" : "#ffffff";
        string border = isDarkMode ? "#30363d" : "#d0d7de";

        return $$"""
<!DOCTYPE html>
<html>
<head>
    <meta charset="UTF-8">
    <style>
        body {
            font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", "Microsoft YaHei", sans-serif;
            background-color: {{bg}};
            color: {{fg}};
            display: flex;
            align-items: center;
            justify-content: center;
            height: 100vh;
            margin: 0;
            padding: 20px;
            box-sizing: border-box;
            user-select: none;
        }
        .empty-card {
            background-color: {{cardBg}};
            border: 2px dashed {{border}};
            border-radius: 12px;
            padding: 40px 60px;
            text-align: center;
            max-width: 500px;
            box-shadow: 0 4px 12px rgba(0,0,0,0.05);
        }
        .icon {
            font-size: 56px;
            margin-bottom: 16px;
        }
        h2 {
            margin: 0 0 10px 0;
            font-size: 22px;
            color: {{(isDarkMode ? "#c9d1d9" : "#24292f")}};
        }
        p {
            margin: 0 0 20px 0;
            line-height: 1.6;
            font-size: 14px;
        }
        .shortcut {
            display: inline-block;
            background: {{(isDarkMode ? "#21262d" : "#f3f4f6")}};
            padding: 4px 10px;
            border-radius: 6px;
            border: 1px solid {{border}};
            font-size: 12px;
            font-family: monospace;
            margin: 4px;
        }
    </style>
</head>
<body>
    <div class="empty-card">
        <div class="icon">📖</div>
        <h2>Markdown Reader</h2>
        <p>Kéo và thả file <b>.md</b> vào đây, hoặc nhấn các nút ở thanh công cụ phía trên để mở file hoặc thư mục bài học.</p>
        <div>
            <span class="shortcut">Ctrl + O : Mở file .md</span>
            <span class="shortcut">Ctrl + Shift + O : Mở thư mục</span>
        </div>
    </div>
</body>
</html>
""";
    }

    private static string GetGitHubMarkdownCss(bool isDark)
    {
        string bg = isDark ? "#0d1117" : "#ffffff";
        string text = isDark ? "#c9d1d9" : "#1f2328";
        string mutedText = isDark ? "#8b949e" : "#656d76";
        string border = isDark ? "#30363d" : "#d0d7de";
        string borderMuted = isDark ? "#21262d" : "#eaecef";
        string codeBg = isDark ? "rgba(110,118,129,0.4)" : "#eff1f3";
        string blockquoteBorder = isDark ? "#388bfd" : "#0969da";
        string tableZebra = isDark ? "#161b22" : "#f6f8fa";
        string linkColor = isDark ? "#58a6ff" : "#0969da";

        return $$"""
        * {
            box-sizing: border-box;
        }
        body {
            margin: 0;
            padding: 32px 48px;
            background-color: {{bg}};
            color: {{text}};
            font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", "Microsoft YaHei", "Noto Sans", Helvetica, Arial, sans-serif;
            font-size: 16px;
            line-height: 1.65;
            word-wrap: break-word;
        }
        .markdown-body {
            max-width: 980px;
            margin: 0 auto;
        }
        a {
            color: {{linkColor}};
            text-decoration: none;
        }
        a:hover {
            text-decoration: underline;
        }
        h1, h2, h3, h4, h5, h6 {
            margin-top: 24px;
            margin-bottom: 16px;
            font-weight: 600;
            line-height: 1.25;
            color: {{text}};
        }
        h1 {
            font-size: 2em;
            padding-bottom: 0.3em;
            border-bottom: 1px solid {{borderMuted}};
        }
        h2 {
            font-size: 1.5em;
            padding-bottom: 0.3em;
            border-bottom: 1px solid {{borderMuted}};
        }
        h3 { font-size: 1.25em; }
        h4 { font-size: 1em; }
        p {
            margin-top: 0;
            margin-bottom: 16px;
        }
        blockquote {
            margin: 0 0 16px 0;
            padding: 0 1em;
            color: {{mutedText}};
            border-left: 0.25em solid {{blockquoteBorder}};
            background: {{(isDark ? "rgba(56,139,253,0.05)" : "rgba(9,105,218,0.03)")}};
            border-radius: 0 4px 4px 0;
        }
        blockquote > :first-child {
            margin-top: 0;
        }
        blockquote > :last-child {
            margin-bottom: 0;
        }
        ul, ol {
            margin-top: 0;
            margin-bottom: 16px;
            padding-left: 2em;
        }
        li + li {
            margin-top: 0.25em;
        }
        hr {
            height: 0.25em;
            padding: 0;
            margin: 24px 0;
            background-color: {{borderMuted}};
            border: 0;
        }
        table {
            border-spacing: 0;
            border-collapse: collapse;
            margin-top: 16px;
            margin-bottom: 24px;
            width: 100%;
            overflow: auto;
            display: table;
        }
        table th, table td {
            padding: 10px 14px;
            border: 1px solid {{border}};
            text-align: left;
        }
        table th {
            font-weight: 600;
            background-color: {{(isDark ? "#21262d" : "#f6f8fa")}};
        }
        table tr:nth-child(2n) {
            background-color: {{tableZebra}};
        }
        code {
            padding: 0.2em 0.4em;
            margin: 0;
            font-size: 85%;
            white-space: break-spaces;
            background-color: {{codeBg}};
            border-radius: 6px;
            font-family: ui-monospace, SFMono-Regular, "SF Mono", Menlo, Consolas, "Liberation Mono", monospace;
        }
        pre {
            padding: 16px;
            overflow: auto;
            font-size: 85%;
            line-height: 1.45;
            background-color: {{(isDark ? "#161b22" : "#f6f8fa")}};
            border: 1px solid {{border}};
            border-radius: 6px;
            margin-bottom: 16px;
        }
        pre code {
            padding: 0;
            margin: 0;
            background-color: transparent;
            border: 0;
        }
        img {
            max-width: 100%;
            box-sizing: content-box;
            border-radius: 4px;
        }
        input[type="checkbox"] {
            margin-right: 6px;
            vertical-align: middle;
        }
        """;
    }
}
