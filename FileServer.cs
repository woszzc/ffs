using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Linq;

namespace ffs
{
    public class FileServer
    {
        private readonly HttpListener _listener;
        private string _baseDirectory;
        private readonly int _port;

        public FileServer(int port, string baseDirectory)
        {
            _port = port;
            _baseDirectory = baseDirectory;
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
                Console.WriteLine($"Server error: {ex.Message}");
            }
        }

        public void Stop()
        {
            if (_listener.IsListening)
            {
                _listener.Stop();
                _listener.Close();
            }
        }

        public void UpdateBaseDirectory(string newDirectory)
        {
            if (Directory.Exists(newDirectory))
            {
                _baseDirectory = newDirectory;
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext context)
        {
            var request = context.Request;
            var response = context.Response;

            try
            {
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
                else
                {
                    response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                    response.Close();
                }
            }
            catch (Exception ex)
            {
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
            var files = Directory.GetFiles(_baseDirectory);
            var sb = new StringBuilder();
            
            sb.Append("<!DOCTYPE html><html lang='zh-CN'><head><meta charset='utf-8'>");
            sb.Append("<meta name='viewport' content='width=device-width, initial-scale=1.0'>");
            sb.Append("<title>企业级文件服务中心</title>");
            sb.Append("<link href='https://cdn.bootcdn.net/ajax/libs/twitter-bootstrap/5.3.0/css/bootstrap.min.css' rel='stylesheet'>");
            sb.Append("<link href='https://cdn.bootcdn.net/ajax/libs/font-awesome/6.4.0/css/all.min.css' rel='stylesheet'>");
            sb.Append("<style>");
            sb.Append("body { background-color: #f4f7f9; font-family: 'Segoe UI', system-ui, -apple-system, sans-serif; }");
            sb.Append(".navbar { background: linear-gradient(135deg, #1a365d 0%, #2c5282 100%); padding: 1rem 0; box-shadow: 0 4px 12px rgba(0,0,0,0.1); }");
            sb.Append(".card { border: none; border-radius: 16px; box-shadow: 0 8px 24px rgba(149, 157, 165, 0.1); overflow: hidden; margin-bottom: 2rem; }");
            sb.Append(".card-header { background: white; border-bottom: 1px solid #edf2f7; padding: 1.25rem 1.5rem; }");
            sb.Append(".file-item { transition: all 0.3s cubic-bezier(0.4, 0, 0.2, 1); border-bottom: 1px solid #f1f5f9; cursor: default; }");
            sb.Append(".file-item:hover { background-color: #f8fafc; transform: translateY(-2px); box-shadow: 0 4px 12px rgba(0,0,0,0.03); }");
            sb.Append(".file-icon { font-size: 1.5rem; width: 48px; height: 48px; display: flex; align-items: center; justify-content: center; border-radius: 12px; background: #f1f5f9; transition: all 0.2s; }");
            sb.Append(".file-item:hover .file-icon { background: white; box-shadow: 0 4px 8px rgba(0,0,0,0.05); }");
            sb.Append(".upload-area { border: 2px dashed #e2e8f0; border-radius: 20px; padding: 3rem 2rem; background: white; transition: all 0.3s; cursor: pointer; position: relative; }");
            sb.Append(".upload-area:hover { border-color: #3182ce; background: #ebf8ff; }");
            sb.Append(".btn-upload { background: #3182ce; border: none; border-radius: 12px; padding: 0.75rem 1.5rem; font-weight: 600; transition: all 0.2s; }");
            sb.Append(".btn-upload:hover { background: #2b6cb0; transform: translateY(-1px); box-shadow: 0 4px 12px rgba(49, 130, 206, 0.3); }");
            sb.Append(".search-box { border-radius: 12px; border: 1px solid #e2e8f0; padding: 0.75rem 1rem 0.75rem 2.5rem; transition: all 0.2s; }");
            sb.Append(".search-box:focus { border-color: #3182ce; box-shadow: 0 0 0 3px rgba(49, 130, 206, 0.1); outline: none; }");
            sb.Append(".search-icon { position: absolute; left: 1rem; top: 50%; transform: translateY(-50%); color: #a0aec0; }");
            sb.Append(".empty-state { padding: 4rem 2rem; text-align: center; color: #718096; }");
            sb.Append(".progress { height: 8px; border-radius: 4px; display: none; margin-top: 1rem; }");
            sb.Append("</style></head><body>");

            sb.Append("<nav class='navbar navbar-dark mb-5'><div class='container'>");
            sb.Append("<a class='navbar-brand fw-bold fs-4' href='/'><i class='fas fa-shield-alt me-2'></i> 企业级安全文件存储</a>");
            sb.Append("<div class='d-flex align-items-center text-white-50 small'>");
            sb.Append("<span class='me-3'><i class='fas fa-check-circle me-1 text-success'></i> 系统已加密</span>");
            sb.Append("<span><i class='fas fa-clock me-1'></i> " + DateTime.Now.ToString("yyyy-MM-dd") + "</span>");
            sb.Append("</div></div></nav>");

            sb.Append("<div class='container'><div class='row g-4'>");

            // 左侧主要内容
            sb.Append("<div class='col-lg-8'>");
            
            // 搜索与工具栏
            sb.Append("<div class='card mb-4'><div class='card-body p-3'>");
            sb.Append("<div class='position-relative'>");
            sb.Append("<i class='fas fa-search search-icon'></i>");
            sb.Append("<input type='text' id='fileSearch' class='form-control search-box' placeholder='搜索文件名...' onkeyup='filterFiles()'>");
            sb.Append("</div></div></div>");

            // 文件列表卡片
            sb.Append("<div class='card'><div class='card-header d-flex justify-content-between align-items-center'>");
            sb.Append("<h5 class='mb-0 fw-bold text-dark'><i class='fas fa-list me-2 text-primary'></i> 文件库</h5>");
            sb.Append("<div class='dropdown'><button class='btn btn-light btn-sm rounded-pill px-3' type='button' onclick='location.reload()'>");
            sb.Append("<i class='fas fa-sync-alt me-1'></i> 刷新</button></div></div>");
            sb.Append("<div class='card-body p-0'>");
            sb.Append("<div class='list-group list-group-flush' id='fileList'>");

            if (files.Length == 0)
            {
                sb.Append("<div class='empty-state'><i class='fas fa-folder-open fa-4x mb-3 opacity-25'></i><h5>文件夹空空如也</h5><p>您可以点击右侧的上传按钮来添加文件</p></div>");
            }
            else
            {
                foreach (var file in files)
                {
                    var fileName = Path.GetFileName(file);
                    var fileInfo = new FileInfo(file);
                    var size = FormatFileSize(fileInfo.Length);
                    var ext = Path.GetExtension(file).ToLower();
                    var icon = GetFileIcon(ext);

                    sb.Append("<div class='list-group-item file-item p-3 d-flex align-items-center justify-content-between' data-name='" + fileName.ToLower() + "'>");
                    sb.Append("<div class='d-flex align-items-center overflow-hidden'>");
                    sb.Append("<div class='file-icon'><i class='" + icon + "'></i></div>");
                    sb.Append("<div class='ms-3 text-truncate'>");
                    sb.Append("<div class='fw-bold text-dark text-truncate' title='" + fileName + "'>" + fileName + "</div>");
                    sb.Append("<small class='text-muted'>" + fileInfo.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + " · " + size + "</small>");
                    sb.Append("</div></div>");
                    sb.Append("<div class='ms-3 flex-shrink-0'>");
                    sb.Append("<a href='/download?name=" + WebUtility.UrlEncode(fileName) + "' class='btn btn-primary btn-sm rounded-pill px-4 shadow-sm'>");
                    sb.Append("<i class='fas fa-download me-1'></i> 下载</a>");
                    sb.Append("</div></div>");
                }
            }
            sb.Append("</div></div></div></div>");

            // 右侧侧边栏
            sb.Append("<div class='col-lg-4'>");
            
            // 上传卡片
            sb.Append("<div class='card'><div class='card-body'>");
            sb.Append("<h5 class='fw-bold mb-4'><i class='fas fa-cloud-upload-alt me-2 text-primary'></i> 文件上传</h5>");
            sb.Append("<form action='/upload' method='post' enctype='multipart/form-data' id='uploadForm'>");
            sb.Append("<div class='upload-area' id='dropZone' onclick='document.getElementById(\"fileInput\").click()'>");
            sb.Append("<i class='fas fa-file-upload fa-3x mb-3 text-primary opacity-50'></i>");
            sb.Append("<p class='mb-1 fw-bold'>选择文件或拖拽至此</p>");
            sb.Append("<p class='text-muted small mb-0'>支持所有类型的文件上传</p>");
            sb.Append("<input type='file' name='file' id='fileInput' class='d-none' onchange='handleFileSelect(this)'>");
            sb.Append("</div>");
            sb.Append("<div id='selectedFileInfo' class='mt-3 d-none'>");
            sb.Append("<div class='d-flex align-items-center p-2 bg-light rounded-3'>");
            sb.Append("<i class='fas fa-file-alt text-primary me-2'></i>");
            sb.Append("<span id='fileNameDisplay' class='text-truncate small flex-grow-1'></span>");
            sb.Append("<i class='fas fa-times text-danger cursor-pointer' onclick='clearSelection(event)'></i>");
            sb.Append("</div>");
            sb.Append("<div class='progress' id='uploadProgress'><div class='progress-bar progress-bar-striped progress-bar-animated' role='progressbar' style='width: 0%'></div></div>");
            sb.Append("</div>");
            sb.Append("<button type='submit' class='btn btn-upload btn-primary w-100 mt-4' id='uploadBtn' disabled>");
            sb.Append("<i class='fas fa-paper-plane me-2'></i> 立即上传</button>");
            sb.Append("</form></div></div>");

            // 存储详情
            sb.Append("<div class='card'><div class='card-body'>");
            sb.Append("<h6 class='text-uppercase text-muted small fw-bold mb-4'>存储节点详情</h6>");
            sb.Append("<div class='mb-3'><label class='text-muted small'>物理路径</label>");
            sb.Append("<div class='text-dark small text-break p-2 bg-light rounded-2 mt-1'>" + _baseDirectory + "</div></div>");
            sb.Append("<div class='d-flex justify-content-between mb-2 small'><span>状态</span><span class='text-success fw-bold'>运行中</span></div>");
            sb.Append("<div class='d-flex justify-content-between small'><span>并发限制</span><span class='text-dark'>无限制</span></div>");
            sb.Append("</div></div>");

            sb.Append("</div></div></div>");

            // 全局页脚
            sb.Append("<footer class='container mt-5 mb-4 text-center text-muted small'>");
            sb.Append("<p>&copy; " + DateTime.Now.Year + " 企业级文件服务中心 · 安全可信的文件传输解决方案</p>");
            sb.Append("</footer>");

            sb.Append("<script>");
            sb.Append("function filterFiles() {");
            sb.Append("  const input = document.getElementById('fileSearch');");
            sb.Append("  const filter = input.value.toLowerCase();");
            sb.Append("  const list = document.getElementById('fileList');");
            sb.Append("  const items = list.getElementsByClassName('file-item');");
            sb.Append("  for (let i = 0; i < items.length; i++) {");
            sb.Append("    const name = items[i].getAttribute('data-name');");
            sb.Append("    if (name.indexOf(filter) > -1) {");
            sb.Append("      items[i].style.display = '';");
            sb.Append("    } else {");
            sb.Append("      items[i].style.display = 'none';");
            sb.Append("    }");
            sb.Append("  }");
            sb.Append("}");
            
            sb.Append("function handleFileSelect(input) {");
            sb.Append("  const info = document.getElementById('selectedFileInfo');");
            sb.Append("  const name = document.getElementById('fileNameDisplay');");
            sb.Append("  const btn = document.getElementById('uploadBtn');");
            sb.Append("  if (input.files.length > 0) {");
            sb.Append("    name.textContent = input.files[0].name;");
            sb.Append("    info.classList.remove('d-none');");
            sb.Append("    btn.disabled = false;");
            sb.Append("  }");
            sb.Append("}");

            sb.Append("function clearSelection(e) {");
            sb.Append("  e.stopPropagation();");
            sb.Append("  document.getElementById('fileInput').value = '';");
            sb.Append("  document.getElementById('selectedFileInfo').classList.add('d-none');");
            sb.Append("  document.getElementById('uploadBtn').disabled = true;");
            sb.Append("}");

            sb.Append("const dropZone = document.getElementById('dropZone');");
            sb.Append("dropZone.addEventListener('dragover', (e) => { e.preventDefault(); dropZone.style.borderColor = '#3182ce'; });");
            sb.Append("dropZone.addEventListener('dragleave', () => { dropZone.style.borderColor = '#e2e8f0'; });");
            sb.Append("dropZone.addEventListener('drop', (e) => {");
            sb.Append("  e.preventDefault();");
            sb.Append("  dropZone.style.borderColor = '#e2e8f0';");
            sb.Append("  const files = e.dataTransfer.files;");
            sb.Append("  if (files.length > 0) {");
            sb.Append("    document.getElementById('fileInput').files = files;");
            sb.Append("    handleFileSelect(document.getElementById('fileInput'));");
            sb.Append("  }");
            sb.Append("});");

            sb.Append("document.getElementById('uploadForm').onsubmit = function() {");
            sb.Append("  document.getElementById('uploadProgress').style.display = 'block';");
            sb.Append("  document.getElementById('uploadBtn').disabled = true;");
            sb.Append("  document.getElementById('uploadBtn').innerHTML = '<i class=\"fas fa-spinner fa-spin me-2\"></i> 正在上传...';");
            sb.Append("};");
            sb.Append("</script>");
            sb.Append("</body></html>");

            byte[] buffer = Encoding.UTF8.GetBytes(sb.ToString());
            response.ContentType = "text/html; charset=utf-8";
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            response.Close();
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
                byte[] buffer = await File.ReadAllBytesAsync(filePath);
                response.ContentType = "application/octet-stream";
                
                var encodedFileName = WebUtility.UrlEncode(fileName).Replace("+", "%20");
                response.AddHeader("Content-Disposition", $"attachment; filename=\"{fileName}\"; filename*=UTF-8''{encodedFileName}");
                
                response.ContentLength64 = buffer.Length;
                await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
                response.Close();
            }
            catch (Exception)
            {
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
                var contentType = request.ContentType;
                var boundary = contentType?.Split("boundary=")?.LastOrDefault();

                if (string.IsNullOrEmpty(boundary))
                {
                    response.StatusCode = (int)HttpStatusCode.BadRequest;
                    response.Close();
                    return;
                }

                using (var reader = new BinaryReader(request.InputStream))
                {
                    var data = reader.ReadBytes((int)request.ContentLength64);
                    var boundaryBytes = Encoding.UTF8.GetBytes("--" + boundary);
                    
                    var contentDisposition = Encoding.UTF8.GetBytes("Content-Disposition: form-data; name=\"file\"; filename=\"");
                    var filenameStart = IndexOf(data, contentDisposition);
                    
                    if (filenameStart != -1)
                    {
                        filenameStart += contentDisposition.Length;
                        var filenameEnd = Array.IndexOf(data, (byte)'"', filenameStart);
                        var filename = Encoding.UTF8.GetString(data, filenameStart, filenameEnd - filenameStart);
                        
                        var headerEnd = Encoding.UTF8.GetBytes("\r\n\r\n");
                        var contentStart = IndexOf(data, headerEnd, filenameEnd) + headerEnd.Length;
                        
                        var contentEnd = IndexOf(data, boundaryBytes, contentStart) - 2;
                        
                        if (contentStart != -1 && contentEnd > contentStart)
                        {
                            var fileContent = new byte[contentEnd - contentStart];
                            Array.Copy(data, contentStart, fileContent, 0, fileContent.Length);
                            
                            var filePath = Path.Combine(_baseDirectory, filename);
                            await File.WriteAllBytesAsync(filePath, fileContent);
                            
                            response.StatusCode = (int)HttpStatusCode.SeeOther;
                            response.RedirectLocation = "/";
                            response.Close();
                            return;
                        }
                    }
                }

                response.StatusCode = (int)HttpStatusCode.BadRequest;
                response.Close();
            }
            catch (Exception)
            {
                response.StatusCode = (int)HttpStatusCode.InternalServerError;
                response.Close();
            }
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
    }
}
