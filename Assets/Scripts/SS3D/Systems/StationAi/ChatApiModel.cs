using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Asks a service that speaks the OpenAI-style chat API (<c>/chat/completions</c>): DeepSeek, most hosts, and models
    /// run at home. Never follows a redirect, which would carry the key to another address.
    /// </summary>
    public sealed class ChatApiModel : IStationAiModel
    {
        private const int MaxOutputTokens = 4000;
        /// <summary>A shown error is cut to this; services answer with whole pages.</summary>
        private const int MaxErrorLength = 200;

        private readonly StationAiConfig _config;
        private readonly List<UnityWebRequest> _open = new();
        private bool _disposed;

        public ChatApiModel(StationAiConfig config) => _config = config;

        public void Ask(StationAiRequest request, Action<StationAiReply> done)
        {
            byte[] body = Encoding.UTF8.GetBytes(Body(request, _config.Address));
            UnityWebRequest web = new(new Uri(_config.Address, "chat/completions"), UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(body),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = request.TimeoutSeconds,
                redirectLimit = 0,
            };
            web.SetRequestHeader("Content-Type", "application/json");
            web.SetRequestHeader("Authorization", "Bearer " + _config.Key);
            _open.Add(web);
            web.SendWebRequest().completed += _ => Finish(web, done);
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (UnityWebRequest web in _open.ToArray()) web.Abort();
        }

        /// <summary>The request as the service reads it. DeepSeek thinks only when told to; other services may refuse the field.</summary>
        public static string Body(StationAiRequest request, Uri address)
        {
            ChatRequest chat = address.Host.EndsWith("deepseek.com", StringComparison.OrdinalIgnoreCase)
                ? new ThinkingChatRequest()
                : new ChatRequest();
            chat.model = request.Model;
            chat.messages = new[]
            {
                new ChatMessage { role = "system", content = request.Brief },
                new ChatMessage { role = "user", content = request.Situation },
            };
            return JsonUtility.ToJson(chat);
        }

        /// <summary>Reads the service's answer to a call that went through.</summary>
        public static StationAiReply Read(string json)
        {
            ChatReply reply;
            try
            {
                reply = JsonUtility.FromJson<ChatReply>(json);
            }
            catch (ArgumentException)
            {
                return StationAiReply.Fail("the service's reply isn't readable");
            }

            string text = reply?.choices is { Length: > 0 } ? reply.choices[0].message?.content : null;
            ChatUsage counted = reply?.usage ?? new ChatUsage();
            int cached = counted.prompt_cache_hit_tokens;
            StationAiUsage usage = new(cached, counted.prompt_tokens - cached, counted.completion_tokens,
                counted.completion_tokens_details?.reasoning_tokens ?? 0);
            if (!string.IsNullOrWhiteSpace(text)) return StationAiReply.Answered(text, usage);
            // "length" means it thought until nothing was left to answer with, which is billed.
            string reason = reply?.choices is { Length: > 0 } ? StationAiText.OneLine(reply.choices[0].finish_reason ?? "", 40) : "";
            return StationAiReply.Fail("the service's reply is empty" + (reason.Length > 0 ? $" ({reason})" : ""), usage);
        }

        private void Finish(UnityWebRequest web, Action<StationAiReply> done)
        {
            _open.Remove(web);
            StationAiReply reply;
            if (web.result == UnityWebRequest.Result.Success)
                reply = Read(web.downloadHandler.text);
            else
                reply = StationAiReply.Fail(StationAiText.OneLine($"{web.responseCode} {web.error}", MaxErrorLength));
            web.Dispose();
            if (!_disposed) done(reply);
        }

        // The field names are the service's.
        [Serializable]
        private class ChatRequest
        {
            public string model;
            public ChatMessage[] messages;
            public Kind response_format = new() { type = "json_object" };
            public int max_tokens = MaxOutputTokens;
        }

        [Serializable]
        private sealed class ThinkingChatRequest : ChatRequest
        {
            // Without it the AI bolted crew in with a fire (the plan's trial, Phase 0).
            public Kind thinking = new() { type = "enabled" };
        }

        [Serializable]
        private sealed class Kind
        {
            public string type;
        }

        [Serializable]
        private sealed class ChatMessage
        {
            public string role;
            public string content;
        }

        [Serializable]
        private sealed class ChatReply
        {
            public ChatChoice[] choices;
            public ChatUsage usage;
        }

        [Serializable]
        private sealed class ChatChoice
        {
            public ChatMessage message;
            public string finish_reason;
        }

        [Serializable]
        private sealed class ChatUsage
        {
            public int prompt_tokens;
            public int completion_tokens;
            public int prompt_cache_hit_tokens;
            public ChatOutputDetails completion_tokens_details;
        }

        [Serializable]
        private sealed class ChatOutputDetails
        {
            public int reasoning_tokens;
        }
    }
}
