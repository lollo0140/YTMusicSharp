using System.Globalization;
using System.Text.Json.Nodes;
using YoutubeDLSharp;
using YoutubeDLSharp.Options;
using CliWrap;

namespace YoutubeMusic;

public class Misc
{

    private readonly YTMusicSharp yt;
    private readonly JsonObject? youtubHeaders;
    internal Misc(JsonObject headers, YTMusicSharp yT)
    {
        yt = yT;
        youtubHeaders = headers;
    }

    public async Task<JsonObject> GetLyrics(
            string name,
            string artist,
            string? album = null,
            int? duration = null
        )
    {

        var queryParams = new Dictionary<string, string>
            {
                { "track_name", name },
                { "artist_name", artist },
            };

        if (album != null)
        {
            queryParams.Add("album_name", album);
        }

        if (duration != null)
        {
            queryParams.Add("duration", duration.ToString()!);
        }


        using var content = new FormUrlEncodedContent(queryParams);
        string queryString = await content.ReadAsStringAsync();
        string completeQuery = $"https://lrclib.net/api/get?{queryString}";

        var res = await new HttpClient().GetAsync(completeQuery);

        JsonObject? rBody = (JsonObject?)JsonNode.Parse(await res.Content.ReadAsStringAsync());


        if (rBody == null) return [];

        string syncLyrics = rBody?["syncedLyrics"]?.GetValue<string>() ?? "";


        List<string> sliced = [.. syncLyrics.Split("\n")];

        JsonArray formatted = [];

        sliced.ForEach(x =>
        {

            if (x.Length < 2)
            {
                return;
            }

            int start = 1;
            int end = x.IndexOf(']', start);

            string timestamp = x.Substring(start, end - start);

            string content = x[(end + 2)..];


            if (TimeSpan.TryParseExact(timestamp, @"mm\:ss\.ff", CultureInfo.InvariantCulture, out TimeSpan timeSpan))
            {
                double totalSeconds = timeSpan.TotalSeconds; // Es: 9.35

                JsonObject node = new()
                {
                    ["timestamp"] = timestamp,
                    ["seconds"] = (int)totalSeconds,
                    ["content"] = content
                };
                formatted.Add(node);
            }
        });


        JsonObject finalResult = new()
        {
            ["plainLyrics"] = rBody?["plainLyrics"]?.GetValue<string>() ?? "",
            ["syncedLyrics"] = formatted
        };

        return finalResult;
    }


    public async Task TryDownloadTrackVisualizer(string downloadPath, string name, string artist, string? album = null)
    {

        string baseSearchQuery = $"{name.ToLower()} {artist.ToLower()} {(album != null ? album.ToLower() : "")}";

        var videos = await yt.SearchEndpoint.IncognitoSpecificSearch($"{baseSearchQuery} official visualizer", ContentType.Video);


        JsonObject match = [];

        //VIDEO SEARCH
        foreach (JsonObject? item in (videos?["results"]?.AsArray() ?? []).Cast<JsonObject>())
        {
            if (item == null) continue;

            bool titleMatch = (item?["title"]?.GetValue<string>() ?? "").ToLower().Equals(name.ToLower());
            bool artistMatch = (item?["artists"]?[0]?["artistName"]?.GetValue<string>() ?? "").ToLower().Equals(artist.ToLower());

            if (titleMatch && artistMatch)
            {
                match = item?.DeepClone() as JsonObject ?? [];
                break;
            }

        }

        string? id = match?["id"]?.GetValue<string>() ?? null;

        if (id == null) return;

        string tempPath = Path.GetFullPath("./temp");
        if (!Directory.Exists(tempPath))
        {
            Directory.CreateDirectory(tempPath);
        }


        //EXTRACTING VIDEO INFOS
        string title = match?["title"]?.GetValue<string>() ?? "";
        string artistName = match?["artists"]?[0]?["artistName"]?.GetValue<string>() ?? "";


        //DOWNLOADING ORIGINAL VIDEO
        string tempVideoDownloadPath = Path.Join(tempPath, $"temp-{title}-{artistName}.mp4");

        var options = new OptionSet()
        {
            Format = "bestvideo[height<=360]+bestaudio/best[height<=360]/best",
            RecodeVideo = VideoRecodeFormat.Mp4,
            Output = tempVideoDownloadPath,
        };


        await YTMusicSharp.EnsureYtDlpAsync();
        var downloader = yt.GetVideoGetter();

        System.Console.WriteLine($"downloading {id} | {title} by {artistName}");
        var result = await downloader.RunVideoDownload($"https://www.youtube.com/watch?v={id}", overrideOptions: options);

        if (!result.Success) return;

        System.Console.WriteLine("done");

        //TRIMMING VIDEO AND REMOVING AUDIO

        System.Console.WriteLine("trimming video");
        var cliResult = await Cli.Wrap("ffmpeg").WithArguments([
            "-y",
            "-ss", "00:00:00",
            "-i",
            tempVideoDownloadPath,
            "-t", "00:00:15",
            "-c:v",
            "copy",
            "-an",
            downloadPath
        ]).ExecuteAsync();

        System.Console.WriteLine("done");


    }


}
