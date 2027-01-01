using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Raden.Audio;
namespace Raden.Net;

public enum JobState { Waiting, Working, Done, Failed, Stopped }

/// <summary>One download, from the choice to the finished file with its name, cover and tags.</summary>
public sealed class Job {
    public readonly Found What; public readonly Song Song; public readonly bool Video; public string To; public volatile JobState State; public volatile string Step = "Waiting"; public float Progress = -1; public string Speed = ""; public NetError Error; readonly CancellationTokenSource _stop = new(); public bool Told;
    public Job(Found what, Song song, bool video, string to) { What = what; Song = song; Video = video; To = to; }
    Task<string> _info; /// <summary>Begins with the questions while the person is still choosing a place for the file.</summary>
    public void Warm(Task<string> soon = null) { var ct = _stop.Token; _info = What.Info != null ? Task.FromResult(What.Info) : soon ?? Task.Run(async () => { try { return await Finder.Info(What.Url, ct); } catch (Exception e) { if (e is not OperationCanceledException) Log.Write("ahead: " + e.Message); return null; } }); _ = Task.Run(async () => { try { await Tools.Ffmpeg(null, ct); } catch { } }); }
    /// <summary>Removes what a run that ended badly may have left behind.</summary>
    public static void Sweep() { try { var d = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "raden-get")); if (d.Exists) foreach (var q in d.GetDirectories()) if (DateTime.UtcNow - q.LastWriteTimeUtc > TimeSpan.FromMinutes(20)) q.Delete(true); } catch { } }
    public Job Again() => new(What, Song, Video, To);
    public void Stop() { _stop.Cancel(); if (State == JobState.Waiting) State = JobState.Stopped; }

    // one after the other: kinder to the site, and the last one asked for is the last one that opens
    static readonly SemaphoreSlim _turn = new(1, 1);
    public void Start() => Task.Run(async () => {
        string dir = Path.Combine(Path.GetTempPath(), "raden-get", Guid.NewGuid().ToString("N")); try { await _turn.WaitAsync(_stop.Token); try { State = JobState.Working; Directory.CreateDirectory(dir); await Work(dir, _stop.Token); State = JobState.Done; Log.Write($"download finished: {new FileInfo(To).Length / 1e6:0.0} MB"); } finally { _turn.Release(); } }
        catch (OperationCanceledException) { State = JobState.Stopped; Log.Write("download stopped"); } catch (NetError e) { Error = e; State = JobState.Failed; } catch (Exception e) { Log.Write("download: " + e); Error = new("other", e is UnauthorizedAccessException or IOException ? "The file could not be saved there." : "That did not work."); State = JobState.Failed; } finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
    });
    void Tell(string s, float p) { Step = s; Progress = p; Speed = ""; }
    async Task Work(string dir, CancellationToken ct) {
        Tell("Getting ready", -1); string yt = await Tools.YtDlp(Tell, ct), ff = await Tools.Ffmpeg(Tell, ct); bool tube = What.Url.Contains("youtube.com"); string js = tube ? await Tools.Js(Tell, ct) : null, file = null, info = null; if (_info != null) { Tell("Asking for the song", -1); info = await _info.WaitAsync(ct); } if (info != null) { await File.WriteAllTextAsync(Path.Combine(dir, "info.json"), info, ct); What.Info = null; }
        int refused = 0; for (int turn = 0; file == null; turn++) try { file = await Finder.Signed(c => Once(yt, ff, js, dir, c, ct), tube, ct); } catch (Exception e) when (e is NetError && info != null && !ct.IsCancellationRequested) { info = null; File.Delete(Path.Combine(dir, "info.json")); turn--; } catch (NetError e) when (!ct.IsCancellationRequested) {
            // a site has changed: the newest yt-dlp usually knows about it already. A lost line: once more.
            if (e.Kind == "refused" && refused++ < 3) { Log.Write("refused, asking again"); Tell("Once more", -1); turn--; await Task.Delay(500, ct); continue; } if (e.Kind is "engine" or "refused" && turn == 0 && await Tools.Renew(Tell, ct)) { yt = await Tools.YtDlp(Tell, ct); continue; } if (e.Kind == "network" && turn < 2) { Tell("Once more", -1); await Task.Delay(2500, ct); continue; } if (e.Kind == "site") throw new NetError("gone", "There is nothing to fetch behind this link."); throw; }
        if (Video) file = await Playable(ff, file, dir, ct); Tell("Adding the cover", .985f); byte[] art = await Cover(ct); var t = Song; try { Tags.Write(file, new SongTags(t.Title, t.Artist, t.Album, t.AlbumArtist, t.Track, "From " + What.Url, art)); } catch (Exception e) { Log.Write("tags: " + e.Message); }
        Tell("Saving", .995f); Directory.CreateDirectory(Path.GetDirectoryName(To)); File.Move(file, To, true); Tell("Done", 1); if (Tools.Old) _ = Task.Run(async () => { try { await Tools.Renew(null, default); } catch { } });
    }
    async Task<string> Once(string yt, string ff, string js, string dir, string[] cookies, CancellationToken ct) {
        foreach (var f in Directory.GetFiles(dir, "raden.*")) try { File.Delete(f); } catch { } Tell("Downloading", 0); var err = new StringBuilder(); int part = 0; string was = "";
        var a = new List<string>(Finder.Base) { "--no-playlist", "--newline", "--progress", "--no-mtime", "--no-part", "--retries", "6", "--fragment-retries", "8", "--concurrent-fragments", "4", "--ffmpeg-location", ff, "-P", dir, "-o", "raden.%(ext)s", "--progress-template", "download:RADEN|%(info.format_id)s|%(info.vcodec)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s", "--progress-template", "postprocess:RADENPP|%(progress.postprocessor)s|%(progress.status)s" };
        if (js != null) { a.Add("--js-runtimes"); a.Add(js); } if (Video) a.AddRange(new[] { "-f", "bv*+ba/b", "-S", "res:720,vcodec:h264,acodec:m4a,br", "--merge-output-format", "mp4", "--remux-video", "mp4" }); else a.AddRange(new[] { "-f", "ba/b", "-S", "acodec,abr", "-x", "--audio-format", "mp3", "--audio-quality", "0" }); a.AddRange(cookies); string ij = Path.Combine(dir, "info.json"); if (File.Exists(ij)) { a.Add("--load-info-json"); a.Add(ij); } else { a.Add("--"); a.Add(What.Url); }
        int code = await Tools.Run(yt, a, l => {
            if (l.StartsWith("RADEN|")) { var q = l.Split('|'); if (q[1] != was) { if (was != "") part++; was = q[1]; } double N(int i) => double.TryParse(q[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0; double all = N(4) > 0 ? N(4) : N(5), k = all > 0 ? Math.Clamp(N(3) / all, 0, 1) : 0; float p = Video ? part == 0 ? .82f * (float)k : .82f + .10f * (float)k : .88f * (float)k; Progress = Math.Max(Progress, p); Speed = N(6) > 0 ? $"{N(6) / 1e6:0.0} MB/s" : ""; }
            else if (l.StartsWith("RADENPP|")) { if (l.EndsWith("started")) { bool mp3 = l.Contains("ExtractAudio"), mg = l.Contains("Merger"); if (mp3 || mg) Tell(mp3 ? "Making the MP3" : "Putting picture and sound together", mp3 ? .90f : .94f); } }
        }, l => { lock (err) err.AppendLine(l); }, ct); var got = Directory.GetFiles(dir, "raden.*").FirstOrDefault(f => Path.GetExtension(f).ToLowerInvariant() == (Video ? ".mp4" : ".mp3")); if (got != null && new FileInfo(got).Length > 10000 && code == 0) return got; throw Finder.Explain(err.ToString());
    }
    /// <summary>Windows can play H.264 with AAC everywhere; anything else is converted.</summary>
    async Task<string> Playable(string ff, string file, string dir, CancellationToken ct) {
        var o = new StringBuilder(); await Tools.Run(ff, new[] { "-hide_banner", "-i", file }, null, l => { lock (o) o.AppendLine(l); }, ct, 30); string s = o.ToString(), v = Regex.Match(s, @"Video: (\w+)").Groups[1].Value, au = Regex.Match(s, @"Audio: (\w+)").Groups[1].Value; var dm = Regex.Match(s, @"Duration: (\d+):(\d+):([\d.]+)"); double len = dm.Success ? int.Parse(dm.Groups[1].Value) * 3600 + int.Parse(dm.Groups[2].Value) * 60 + double.Parse(dm.Groups[3].Value, CultureInfo.InvariantCulture) : 0; bool vo = v is "h264" or "", ao = au is "aac" or "mp3" or ""; Log.Write($"got {v} {au} {len:0} s"); if (vo && ao) return file;
        string to = Path.Combine(dir, "play.mp4"); string enc = "h264_mf"; if (!vo) { var e = new StringBuilder(); await Tools.Run(ff, new[] { "-hide_banner", "-encoders" }, l => e.AppendLine(l), null, ct, 20); if (e.ToString().Contains("libx264")) enc = "libx264"; } var a = new List<string> { "-hide_banner", "-y", "-i", file, "-map", "0:v:0", "-map", "0:a:0?" }; if (vo) a.AddRange(new[] { "-c:v", "copy" }); else if (enc == "libx264") a.AddRange(new[] { "-c:v", enc, "-preset", "veryfast", "-crf", "21", "-pix_fmt", "yuv420p" }); else a.AddRange(new[] { "-c:v", enc, "-b:v", "4M", "-pix_fmt", "yuv420p" }); a.AddRange(ao ? new[] { "-c:a", "copy" } : new[] { "-c:a", "aac", "-b:a", "224k" }); a.AddRange(new[] { "-movflags", "+faststart", "-progress", "pipe:1", "-nostats", to });
        Tell("Making it playable", .92f); int c = await Tools.Run(ff, a, l => { if (len > 0 && l.StartsWith("out_time_ms=") && double.TryParse(l[12..], NumberStyles.Float, CultureInfo.InvariantCulture, out var q)) Progress = .92f + .06f * (float)Math.Clamp(q / 1e6 / len, 0, 1); }, null, ct); return c == 0 && File.Exists(to) ? to : file;
    }
    /// <summary>The cover: from the player or the service the song was found in, else the picture of the video, cut square for a song.</summary>
    async Task<byte[]> Cover(CancellationToken ct) {
        if (Song.Art is { Length: > 100 }) return Song.Art; foreach (var u in new[] { Song.ArtUrl, What.Thumb.Replace("mqdefault", "maxresdefault"), What.Thumb }) if (u.StartsWith("http")) try { var b = await Tools.Http.GetByteArrayAsync(u, ct); using var im = Image.FromStream(new MemoryStream(b)); if (im.Width < 100) continue; int s = Math.Min(im.Width, im.Height); if (Video && im.Width != im.Height) s = 0; if (s == 0 || Math.Abs(im.Width - im.Height) < 4 && b[0] == 0xFF) { if (b[0] is 0xFF or 0x89) return b; } int w = s == 0 ? im.Width : s, h = s == 0 ? im.Height : s; using var sq = new Bitmap(w, h, PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(sq)) g.DrawImage(im, new Rectangle(0, 0, w, h), new Rectangle((im.Width - w) / 2, (im.Height - h) / 2, w, h), GraphicsUnit.Pixel); var m = new MemoryStream(); using var ep = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L) } }; sq.Save(m, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), ep); return m.ToArray(); } catch (Exception e) when (!ct.IsCancellationRequested) { Log.Write("cover: " + e.Message); } return null;
    }
}
