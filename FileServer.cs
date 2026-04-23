using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;

namespace ffs
{
    public class FileServer
    {
        private readonly HttpListener _listener;
        private string _baseDirectory;
        private readonly int _port;
        private readonly string _templatePath;

        public event Action<string>? OnLog;

        public FileServer(int port, string baseDirectory)
        {
            _port = port;
            _baseDirectory = baseDirectory;
            _templatePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Web", "index.html");
            
            if (!Directory.Exists(_baseDirectory))
            {
                Directory.CreateDirectory(_baseDirectory);
            }

            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{_port}/");
        }

        public async Task StartAsync()
        {
            try
            {
                _listener.Start();
                Log($"服务启动成功: http://localhost:{_port}/");
                while (_listener.IsListening)
                {
                    try
                    {
                        var context = await _listener.GetContextAsync();
                        _ = Task.Run(() => HandleRequestAsync(context));
                    }
                    catch (HttpListenerException)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"服务器错误: {ex.Message}");
            }
        }

        public void Stop()
        {
            if (_listener.IsListening)
            {
                _listener.Stop();
                _listener.Close();
                Log("服务已停止");
            }
        }

        public void UpdateBaseDirectory(string newDirectory)
        {
            if (Directory.Exists(newDirectory))
            {
                _baseDirectory = newDirectory;
                Log($"存储目录已更新为: {newDirectory}");
            }
        }

        private void Log(string message)
        {
            OnLog?.Invoke($"[{DateTime.Now:HH:mm:ss}] {message}");
        }

        private async Task HandleRequestAsync(HttpListenerContext context)
        {
            var request = context.Request;
            var response = context.Response;

            try
            {
                Log($"{request.HttpMethod} {request.Url?.AbsolutePath}");

                if (request.HttpMethod == "GET")
                {
                    if (request.Url?.AbsolutePath == "/")
                    {
                        await ServeFileListAsync(response);
                    }
                    else if (request.Url?.AbsolutePath == "/download")
                    {
                        await ServeDownloadAsync(request, response);
                    }
                    else
                    {
                        response.StatusCode = (int)HttpStatusCode.NotFound;
                        response.Close();
                    }
                }
                else if (request.HttpMethod == "POST" && request.Url?.AbsolutePath == "/upload")
                {
                    await HandleUploadAsync(request, response);
                }
                else if (request.HttpMethod == "DELETE" && request.Url?.AbsolutePath == "/delete")
                {
                    await HandleDeleteAsync(request, response);
                }
                else
                {
                    response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                    response.Close();
                }
            }
            catch (Exception ex)
            {
                Log($"处理请求出错: {ex.Message}");
                try
                {
                    response.StatusCode = (int)HttpStatusCode.InternalServerError;
                    byte[] errorBuffer = Encoding.UTF8.GetBytes($"Internal Server Error: {ex.Message}");
                    response.ContentLength64 = errorBuffer.Length;
                    await response.OutputStream.WriteAsync(errorBuffer, 0, errorBuffer.Length);
                    response.Close();
                }
                catch { }
            }
        }

        private async Task ServeFileListAsync(HttpListenerResponse response)
        {
            string template = "<html><body>Template not found. Please ensure Web/index.html exists.</body></html>";
            if (File.Exists(_templatePath))
            {
                template = await File.ReadAllTextAsync(_templatePath);
            }

            var files = Directory.GetFiles(_baseDirectory);
            var fileListHtml = new StringBuilder();

            foreach (var file in files)
            {
                var fileName = Path.GetFileName(file);
                var fileInfo = new FileInfo(file);
                var size = FormatFileSize(fileInfo.Length);
                var ext = Path.GetExtension(file).ToLower();
                var icon = GetFileIcon(ext);
                var encodedFileName = WebUtility.UrlEncode(fileName);

                fileListHtml.Append($@"
                    <div class='file-item d-flex align-items-center justify-content-between p-3' data-name='{fileName}'>
                        <div class='d-flex align-items-center overflow-hidden flex-grow-1'>
                            <div class='file-icon'><i class='{icon}'></i></div>
                            <div class='ms-3 text-truncate'>
                                <div class='fw-bold text-dark text-truncate'>{fileName}</div>
                                <div class='text-muted small'>{fileInfo.LastWriteTime:yyyy-MM-dd HH:mm} · {size}</div>
                            </div>
                        </div>
                        <div class='ms-3 d-flex gap-2 flex-shrink-0'>
                            <button onclick=""deleteFile('{encodedFileName}')"" class='btn btn-outline-danger btn-sm rounded-pill px-3'>
                                <i class='fas fa-trash me-1'></i>删除
                            </button>
                            <a href='/download?name={encodedFileName}' class='btn btn-light btn-sm rounded-pill px-3'>
                                <i class='fas fa-download me-1'></i>下载
                            </a>
                        </div>
                    </div>");
            }

            if (files.Length == 0)
            {
                fileListHtml.Append("<div class='text-center py-5 text-muted'><i class='fas fa-folder-open fa-3x mb-3 opacity-20'></i><p>暂无文件内容</p></div>");
            }

            string finalHtml = template
                .Replace("<!-- {{FILE_LIST_CONTENT}} -->", fileListHtml.ToString())
                .Replace("{{STORAGE_PATH}}", _baseDirectory);

            byte[] buffer = Encoding.UTF8.GetBytes(finalHtml);
            response.ContentType = "text/html; charset=utf-8";
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            response.Close();
        }

        private async Task ServeDownloadAsync(HttpListenerRequest request, HttpListenerResponse response)
        {
            var fileName = request.QueryString["name"];
            if (string.IsNullOrEmpty(fileName))
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                response.Close();
                return;
            }

            var filePath = Path.Combine(_baseDirectory, fileName);
            if (!File.Exists(filePath))
            {
                response.StatusCode = (int)HttpStatusCode.NotFound;
                response.Close();
                return;
            }

            try
            {
                Log($"开始下载: {fileName}");
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true))
                {
                    response.ContentType = "application/octet-stream";
                    var encodedFileName = WebUtility.UrlEncode(fileName).Replace("+", "%20");
                    response.AddHeader("Content-Disposition", $"attachment; filename=\"{fileName}\"; filename*=UTF-8''{encodedFileName}");
                    response.ContentLength64 = fs.Length;
                    
                    await fs.CopyToAsync(response.OutputStream);
                    response.Close();
                }
            }
            catch (Exception ex)
            {
                Log($"下载失败: {ex.Message}");
                response.StatusCode = (int)HttpStatusCode.InternalServerError;
                response.Close();
            }
        }

        private async Task HandleUploadAsync(HttpListenerRequest request, HttpListenerResponse response)
        {
            if (!request.HasEntityBody)
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                response.Close();
                return;
            }

            try
            {
                var boundary = GetBoundary(request.ContentType ?? "");
                if (boundary == null)
                {
                    response.StatusCode = (int)HttpStatusCode.BadRequest;
                    response.Close();
                    return;
                }

                Log("开始处理多文件上传...");
                
                using (var stream = request.InputStream)
                {
                    await ParseMultipartFormData(stream, boundary);
                }

                response.StatusCode = (int)HttpStatusCode.SeeOther;
                response.RedirectLocation = "/";
                response.Close();
                Log("所有文件上传完成");
            }
            catch (Exception ex)
            {
                Log($"上传失败: {ex.Message}");
                response.StatusCode = (int)HttpStatusCode.InternalServerError;
                response.Close();
            }
        }

        private async Task HandleDeleteAsync(HttpListenerRequest request, HttpListenerResponse response)
        {
            var fileName = request.QueryString["name"];
            if (string.IsNullOrEmpty(fileName))
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                response.Close();
                return;
            }

            var filePath = Path.Combine(_baseDirectory, fileName);
            if (!File.Exists(filePath))
            {
                response.StatusCode = (int)HttpStatusCode.NotFound;
                response.Close();
                return;
            }

            try
            {
                await Task.Run(() => File.Delete(filePath));
                Log($"文件已删除: {fileName}");
                response.StatusCode = (int)HttpStatusCode.OK;
                byte[] buffer = Encoding.UTF8.GetBytes("File deleted successfully");
                response.ContentLength64 = buffer.Length;
                await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
                response.Close();
            }
            catch (Exception ex)
            {
                Log($"删除失败: {ex.Message}");
                response.StatusCode = (int)HttpStatusCode.InternalServerError;
                response.Close();
            }
        }

        private string? GetBoundary(string contentType)
        {
            var parts = contentType.Split(';');
            foreach (var part in parts)
            {
                var trimmed = part.Trim();
                if (trimmed.StartsWith("boundary="))
                {
                    return trimmed.Substring("boundary=".Length);
                }
            }
            return null;
        }

        private async Task ParseMultipartFormData(Stream stream, string boundary)
        {
            var boundaryBytes = Encoding.UTF8.GetBytes("--" + boundary);
            var endBoundaryBytes = Encoding.UTF8.GetBytes("--" + boundary + "--");
            
            // 使用更稳健的方式解析 Multipart
            // 这里我们手动查找边界并保存文件
            // 注意：对于大文件，应该流式处理，这里简单起见先读入内存处理小文件
            // 如果需要支持超大文件，逻辑需要更复杂
            
            using (var memoryStream = new MemoryStream())
            {
                await stream.CopyToAsync(memoryStream);
                var data = memoryStream.ToArray();
                
                int position = 0;
                while (position < data.Length)
                {
                    int start = IndexOf(data, boundaryBytes, position);
                    if (start == -1) break;
                    
                    position = start + boundaryBytes.Length;
                    
                    // 检查是否是结束边界
                    if (IndexOf(data, endBoundaryBytes, start) == start) break;

                    // 查找文件头结束位置
                    var headerEndBytes = Encoding.UTF8.GetBytes("\r\n\r\n");
                    int headerEnd = IndexOf(data, headerEndBytes, position);
                    if (headerEnd == -1) break;

                    var headerData = Encoding.UTF8.GetString(data, position, headerEnd - position);
                    position = headerEnd + headerEndBytes.Length;

                    // 提取文件名
                    var fileName = GetFileNameFromHeader(headerData);
                    if (string.IsNullOrEmpty(fileName)) continue;

                    // 查找下一个边界作为当前文件内容的结束
                    int nextBoundary = IndexOf(data, boundaryBytes, position);
                    if (nextBoundary == -1) nextBoundary = data.Length;

                    int contentEnd = nextBoundary - 2; // 去掉 \r\n
                    
                    var filePath = Path.Combine(_baseDirectory, fileName);
                    Log($"保存文件: {fileName}");
                    await File.WriteAllBytesAsync(filePath, data[position..contentEnd]);
                    
                    position = nextBoundary;
                }
            }
        }

        private string? GetFileNameFromHeader(string header)
        {
            var lines = header.Split("\r\n");
            foreach (var line in lines)
            {
                if (line.StartsWith("Content-Disposition", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = line.Split(';');
                    foreach (var part in parts)
                    {
                        var trimmed = part.Trim();
                        if (trimmed.StartsWith("filename=", StringComparison.OrdinalIgnoreCase))
                        {
                            return trimmed.Substring("filename=".Length).Trim('"');
                        }
                    }
                }
            }
            return null;
        }

        private int IndexOf(byte[] source, byte[] pattern, int offset = 0)
        {
            for (int i = offset; i <= source.Length - pattern.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < pattern.Length; j++)
                {
                    if (source[i + j] != pattern[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return i;
            }
            return -1;
        }

        private string FormatFileSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double size = bytes;
            int unitIndex = 0;
            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }
            return $"{size:F2} {units[unitIndex]}";
        }

        private string GetFileIcon(string ext)
        {
            return ext switch
            {
                ".pdf" => "fas fa-file-pdf text-danger",
                ".doc" or ".docx" => "fas fa-file-word text-primary",
                ".xls" or ".xlsx" => "fas fa-file-excel text-success",
                ".ppt" or ".pptx" => "fas fa-file-powerpoint text-warning",
                ".jpg" or ".jpeg" or ".png" or ".gif" => "fas fa-file-image text-info",
                ".zip" or ".rar" or ".7z" => "fas fa-file-archive text-secondary",
                ".txt" => "fas fa-file-alt text-muted",
                _ => "fas fa-file text-secondary"
            };
        }
    }
}
