using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MyMinimalist.Core;

namespace MyMinimalist.Ui;

/// <summary>Who made a YouTube video: the channel's name, and its @handle when YouTube gives one.</summary>
internal sealed record VideoOwner(string Name, string? Handle);

/// <summary>
/// Finds which channel made a YouTube video. A video's address only holds its id, so this asks YouTube's public
/// oEmbed endpoint, the one other sites use to embed a video. It sends the video id and nothing else: no cookies,
/// no account. YouTube already knows the video is being watched, since the browser is loading it from YouTube.
/// Answers are kept in memory for as long as the agent runs.
/// </summary>
internal sealed class VideoOwners
{
    public static readonly VideoOwners Shared = new();

    private const int MaxRemembered = 2000;
    private static readonly TimeSpan RetryFailed = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryUnknown = TimeSpan.FromMinutes(10);
    private static readonly HttpClient Http = CreateClient();

    private readonly object gate = new();
    private readonly Dictionary<string, Answer> answers = new(StringComparer.Ordinal);

    /// <summary><paramref name="Owner"/> is null if YouTube didn't say; asked again after <paramref name="RetryAfter"/>.</summary>
    private sealed record Answer(VideoOwner? Owner, DateTime RetryAfter, bool Pending);

    private VideoOwners()
    {
    }

    /// <summary>
    /// For the tab guard, which mustn't wait: true once the answer is known (<paramref name="owner"/> is null if
    /// YouTube couldn't say, e.g. offline), false while YouTube is being asked.
    /// </summary>
    public bool TryFind(string videoId, out VideoOwner? owner)
    {
        owner = null;
        lock (gate)
        {
            if (answers.TryGetValue(videoId, out var known))
            {
                if (known.Pending) return false;
                if (known.Owner is not null || DateTime.UtcNow < known.RetryAfter)
                {
                    owner = known.Owner;
                    return true;
                }
            }
            if (answers.Count >= MaxRemembered) answers.Clear();
            answers[videoId] = new Answer(null, DateTime.MaxValue, Pending: true);
        }
        _ = Task.Run(async () => Remember(videoId, await Ask(videoId).ConfigureAwait(false)));
        return false;
    }

    /// <summary>For the rule editor, when a video link is pasted as a channel. Null if YouTube couldn't say.</summary>
    public async Task<VideoOwner?> FindAsync(string videoId)
    {
        lock (gate)
        {
            if (answers.TryGetValue(videoId, out var known) && known.Owner is not null) return known.Owner;
        }
        var answer = await Ask(videoId).ConfigureAwait(false);
        Remember(videoId, answer);
        return answer.Owner;
    }

    private void Remember(string videoId, Answer answer)
    {
        lock (gate) answers[videoId] = answer;
    }

    private static async Task<Answer> Ask(string videoId)
    {
        try
        {
            var video = "https://www.youtube.com/watch?v=" + videoId;
            using var response = await Http
                .GetAsync("https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(video))
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                // 400/401/404: private, removed, or not a video. Other codes: YouTube is having trouble.
                var status = (int)response.StatusCode;
                return new Answer(null, DateTime.UtcNow + (status is >= 400 and < 500 ? RetryUnknown : RetryFailed), false);
            }
            var json = JsonNode.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            var name = ((string?)json?["author_name"])?.Trim();
            var handle = YouTube.ParseInput((string?)json?["author_url"]);
            if (string.IsNullOrEmpty(name)) name = handle;
            return name is null
                ? new Answer(null, DateTime.UtcNow + RetryUnknown, false)
                : new Answer(new VideoOwner(name, handle), DateTime.MaxValue, false);
        }
        catch (Exception e)
        {
            // Offline, timed out, or an unexpected reply.
            Log.Warn("Couldn't find out which channel made a YouTube video: " + e.Message);
            return new Answer(null, DateTime.UtcNow + RetryFailed, false);
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            Timeout = TimeSpan.FromSeconds(8),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MyMinimalist/{AppInfo.Version}");
        return client;
    }
}
