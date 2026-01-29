using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Unicode;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
});

var app = builder.Build();
app.UseStaticFiles();

// ? FIXED: Direct HTML instead of file read
app.MapGet("/", () => Results.Content(CreateHomePage(), "text/html"));

// CREATE PASTE
app.MapPost("/api/paste", async (HttpContext context) =>
{
    try
    {
        Directory.CreateDirectory("pastes");
        var id = Guid.NewGuid().ToString("N")[..6].ToUpper();

        using var reader = new StreamReader(context.Request.Body);
        var body = await reader.ReadToEndAsync();
        var jsonDoc = JsonDocument.Parse(body);
        var content = jsonDoc.RootElement.GetProperty("content").GetString();

        if (string.IsNullOrWhiteSpace(content))
            return Results.BadRequest("Content required");

        var pasteData = new
        {
            content,
            views = 0,
            created = DateTime.UtcNow,
            expires = DateTime.UtcNow.AddDays(7)
        };

        await File.WriteAllTextAsync($"pastes/{id}.json",
            JsonSerializer.Serialize(pasteData, new JsonSerializerOptions { WriteIndented = true }));

        return Results.Ok(new { id, url = $"/view/{id}" });
    }
    catch
    {
        return Results.Problem("Failed to create paste");
    }
});

// VIEW PASTE
app.MapGet("/view/{id}", async (string id) =>
{
    var path = $"pastes/{id}.json";
    if (!File.Exists(path)) return Results.NotFound("Paste not found");

    try
    {
        var json = await File.ReadAllTextAsync(path);
        using var doc = JsonDocument.Parse(json);
        var paste = doc.RootElement;

        // Check expiration
        if (paste.TryGetProperty("expires", out var expiresProp) &&
            DateTime.TryParse(expiresProp.GetString(), out var expires) &&
            DateTime.UtcNow > expires)
        {
            File.Delete(path);
            return Results.NotFound("Paste expired");
        }

        var content = paste.GetProperty("content").GetString() ?? "";
        var views = paste.GetProperty("views").GetInt32();

        // Update view count
        var updatedPaste = new
        {
            content,
            views = views + 1,
            created = paste.GetProperty("created").GetDateTime(),
            expires = paste.GetProperty("expires").GetDateTime()
        };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(updatedPaste));

        return Results.Content(CreateViewPage(id, content), "text/html");
    }
    catch
    {
        return Results.NotFound("Invalid paste");
    }
});

// HTML Helpers
string CreateHomePage() => $@"
<!DOCTYPE html>
<html>
<head>
    <title>Pastebin Lite - Nandini</title>
    <link href='https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css' rel='stylesheet'>
</head>
<body style='background:#f8f9fa;padding:50px'>
    <div class='container'>
        <h1 class='text-center mb-5' style='color:#0d6efd;font-weight:bold;font-size:3rem'>?? Pastebin Lite</h1>
        <div class='row'>
            <div class='col-md-8 mx-auto'>
                <div class='card shadow-lg border-0'>
                    <div class='card-body p-5'>
                        <textarea id='content' class='form-control mb-4' rows='12' 
                            style='font-size:16px;font-family:monospace;resize:vertical'
                            placeholder='Paste your code, notes, text, or anything...'></textarea>
                        <button onclick='createPaste()' class='btn btn-primary w-100 py-4 fs-4'>
                            ?? Create Shareable Link
                        </button>
                    </div>
                </div>
            </div>
        </div>
    </div>
    <script>
        async function createPaste() {{
            const content = document.getElementById('content').value.trim();
            const btn = event.target;
            if(!content) return alert('Please write something!');

            btn.innerHTML = '? Creating...'; btn.disabled = true;
            try {{
                const res = await fetch('/api/paste', {{
                    method: 'POST',
                    headers: {{'Content-Type':'application/json'}},
                    body: JSON.stringify({{content}})
                }});
                const data = await res.json();
                window.location.href = data.url;
            }} catch {{
                alert('Error creating paste');
            }} finally {{
                btn.innerHTML = '?? Create Shareable Link'; btn.disabled = false;
            }}
        }}
    </script>
</body>
</html>";

string CreateViewPage(string id, string content) => $@"
<!DOCTYPE html>
<html>
<head><title>Paste {id}</title>
<link href='https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css' rel='stylesheet'>
</head>
<body style='background:#f8f9fa;padding:50px'>
    <div class='container'>
        <div class='d-flex justify-content-between align-items-center mb-4'>
            <a href='/' class='btn btn-primary'>? New Paste</a>
            <div>
                <button onclick='navigator.clipboard.writeText(window.location.href);alert(""Copied!"")' class='btn btn-success me-2'>?? Copy Link</button>
                <span class='badge bg-secondary'>ID: {id}</span>
            </div>
        </div>
        <div class='card shadow-lg border-0'>
            <div class='card-body p-0'>
                <pre class='mb-0 p-5' style='background:#1e1e1e;color:#d4d4d4;font-size:15px;line-height:1.6;white-space:pre-wrap;min-height:500px;border-radius:0 0 10px 10px'>{EscapeHtml(content)}</pre>
            </div>
        </div>
    </div>
</body>
</html>";

string EscapeHtml(string s) =>
    s?.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;") ?? "";

app.Run();
