using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using YoutubeDLSharp;
using YoutubeDLSharp.Options;

namespace YoutubeMusic
{
    public enum ContentType
    {
        Track,
        Video,
        Album,
        Artist,
        Playlist,
        Channel,
        Podcast,
        All,
        Text
    }

    public enum ContentFilter
    {
        Albums,
        Playlists,
        Artists,
        Subscribed,
        Podcasts
    }

    public enum LikeStatus
    {
        LIKE,
        DISLIKE,
        NEUTRAL
    }

    public enum DB_filter
    {
        ALBUM,
        PLAYLIST,
        ARTIST,
        LIBRARY,
        CACHEDSONG,
        DOWNLOADED
    }


    public enum AudioQuality
    {
        LOW,
        HIGH
    }

    public class YTMusicSharp
    {
        internal volatile YoutubeDL? videoGetter = null;
        private readonly JsonObject? youtubHeaders = [];

        private static readonly SemaphoreSlim ytDlpSem = new(1, 1);
        private static readonly object ytDlpGetterSync = new();
        private static bool ytDlpReady;
        private static string YtDlpPath => Path.Combine(AppContext.BaseDirectory, Utils.YtDlpBinaryName);

        /// <summary>
        /// Si assicura che yt-dlp.exe sia presente nella cartella dell'app.
        /// Scarica l'ultima release solo se manca; se è vecchio di oltre 14 giorni
        /// lo aggiorna in background senza bloccare la riproduzione.
        /// </summary>
        internal static async Task EnsureYtDlpAsync()
        {
            if (ytDlpReady && File.Exists(YtDlpPath) && new FileInfo(YtDlpPath).Length > 0)
                return;

            await ytDlpSem.WaitAsync();
            try
            {
                string path = YtDlpPath;
                if (ytDlpReady && File.Exists(path) && new FileInfo(path).Length > 0)
                    return;

                if (!File.Exists(path) || new FileInfo(path).Length == 0)
                {
                    Console.WriteLine("[yt-dlp] Download dell'ultima versione...");
                    await Utils.DownloadYtDlp(AppContext.BaseDirectory);
                }
                else if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalDays > 14)
                {
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await ytDlpSem.WaitAsync();
                            Console.WriteLine("[yt-dlp] Aggiornamento in background...");
                            await Utils.DownloadYtDlp(AppContext.BaseDirectory);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[yt-dlp] Aggiornamento non riuscito: {ex.Message}");
                        }
                        finally { ytDlpSem.Release(); }
                    });
                }

                ytDlpReady = true;
            }
            finally
            {
                ytDlpSem.Release();
            }
        }

        internal YoutubeDL GetVideoGetter()
        {
            if (videoGetter != null) return videoGetter;
            lock (ytDlpGetterSync)
            {
                return videoGetter ??= new YoutubeDL { YoutubeDLPath = YtDlpPath };
            }
        }


        //endpoints: -----------------
        public Account AccountEndpoint { get; }
        public Search SearchEndpoint { get; }
        public Browse BrowseEndpoint { get; }
        public Library LibraryEndpoint { get; }
        public Interactions InteractionsEndpoint { get; }
        public Misc Miscellaneous { get; }



        //initialization
        public YTMusicSharp(JsonObject? youtubHeaders = null)
        {
            if (youtubHeaders != null)
            {
                this.youtubHeaders = youtubHeaders;
            }

            this.AccountEndpoint = new Account(this.youtubHeaders!, this);
            this.SearchEndpoint = new Search(this.youtubHeaders!, this);
            this.BrowseEndpoint = new Browse(this.youtubHeaders!, this);
            this.LibraryEndpoint = new Library(this.youtubHeaders!, this);
            this.InteractionsEndpoint = new Interactions(this.youtubHeaders!, this);
            this.Miscellaneous = new Misc(this.youtubHeaders!, this);


            YtWriteLine("api ready to use");
        }

        public async Task<bool> IsUserLogged()
        {
            var _ = await AccountEndpoint.GetLoggedUser();
            return _?["logged"]?.GetValue<bool>() ?? false;
        }

        private static void YtWriteLine(string content)
        {
            System.Console.WriteLine("yt log---------------------");
            System.Console.WriteLine(content);
            System.Console.WriteLine("---------------------------");
        }


        public async Task DownloadVideoById(string id, string path, AudioQuality audioQuality = AudioQuality.HIGH)
        {
            var videoUrl = $"https://youtube.com/watch?v={id}";

            await EnsureYtDlpAsync();
            var downloader = GetVideoGetter();

            var options = new OptionSet
            {
                Format = audioQuality == AudioQuality.HIGH ? "bestaudio[ext=webm]/bestaudio" :
                                                             "worstaudio[ext=webm]/worstaudio",
                Output = path
            };

            var progress = new Progress<DownloadProgress>(p =>
            {
                Console.WriteLine($"[yt-dlp] {p.Progress * 100:F1}% - Velocità: {p.DownloadSpeed}");
            });

            var result = await downloader.RunVideoDownload(
                videoUrl,
                progress: progress,
                overrideOptions: options
            );
        }

    }
}
