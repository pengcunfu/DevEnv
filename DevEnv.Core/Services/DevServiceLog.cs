using System.Text;

namespace DevEnv.Core.Services;

/// <summary>
/// 单个服务的运行日志：文件由服务进程经 cmd 重定向实时写入，DevEnv 只负责
/// 路径规则、回读与解码。日志落盘到用户数据目录，重启程序后仍能翻到上一次运行。
/// </summary>
public sealed class DevServiceLog
{
    /// <summary>回读日志时保留的最大行数，避免长时间运行的服务把界面吃满。</summary>
    public const int MaxLines = 2000;

    /// <summary>严格 UTF-8 解码：遇到非法字节就抛异常，以便回退到系统 ANSI 代码页。</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>系统 ANSI 代码页（简体中文 Windows 为 GBK）。</summary>
    private static readonly Encoding AnsiEncoding = CreateAnsiEncoding();

    /// <summary>
    /// 按行解码子进程输出：先按严格 UTF-8 解，非法字节再按系统 ANSI 代码页解。
    /// PostgreSQL 等原生程序在中文 Windows 上按 GBK 输出，而 npm / node 多为 UTF-8，
    /// 单靠一种编码必然有一边乱码。
    /// </summary>
    public static string DecodeLine(byte[] bytes)
    {
        if (bytes.Length == 0)
            return string.Empty;

        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            text = AnsiEncoding.GetString(bytes);
        }

        // 去掉可能出现在首行的 UTF-8 BOM。
        return text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
    }

    /// <summary>日志文件按「名称 + Id」命名，便于在资源管理器里直接辨认。</summary>
    public static string GetLogPath(string name, string id)
    {
        var safeName = Sanitize(name);
        var safeId = Sanitize(id);
        var fileName = safeName.Length == 0
            ? safeId.Length == 0 ? "service.log" : $"service-{safeId}.log"
            : safeId.Length == 0 ? $"{safeName}.log" : $"{safeName}-{safeId}.log";
        return Path.Combine(AppPaths.LogsDirectory, fileName);
    }

    /// <summary>
    /// 读取日志文件末尾若干行（服务进程正在写入时也要能读，所以以共享读写方式打开）。
    /// 每行独立解码：以服务正在写入、文件尾部可能出现半行字节，整文件统一解码会误判。
    /// </summary>
    public static string ReadTail(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return string.Empty;

        byte[] bytes;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            bytes = memory.ToArray();
        }
        catch
        {
            return string.Empty;
        }

        var lines = new Queue<string>();
        var start = 0;
        for (var i = 0; i <= bytes.Length; i++)
        {
            if (i < bytes.Length && bytes[i] != (byte)'\n')
                continue;

            var end = i;
            // 去掉行尾 \r（CRLF）。
            while (end > start && bytes[end - 1] == (byte)'\r')
                end--;
            lines.Enqueue(DecodeLine(bytes[start..end]));
            while (lines.Count > MaxLines)
                lines.Dequeue();
            start = i + 1;
        }

        return string.Join(Environment.NewLine, lines);
    }

    public static void Delete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;

        try
        {
            File.Delete(path);
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>
    /// 取系统 ANSI 代码页（简体中文 Windows 为 GBK）。
    /// .NET 只内置 UTF-8 / UTF-16 等少数编码，GBK 需要显式注册代码页提供程序。
    /// </summary>
    private static Encoding CreateAnsiEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(0);
        }
        catch
        {
            return Encoding.Latin1;
        }
    }

    private static string Sanitize(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
            return string.Empty;

        var invalid = Path.GetInvalidFileNameChars();
        text = new string(text.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim('-', ' ');
        return text.Length > 32 ? text[..32] : text;
    }
}
