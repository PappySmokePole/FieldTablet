using System;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using SPTushonka.Common.Http;

namespace FieldTablet
{
    /// <summary>Calls to the server half of the mod. Requests run off the game thread; poll <see cref="Request{T}.IsDone"/>.</summary>
    internal static class ServerApi
    {
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };

        public static Request<QuestListResponse> Quests(string location) =>
            new Request<QuestListResponse>("/fieldtablet/quests", new QuestRequest { location = location });

        public static Request<MarkerSyncResponse> SyncMarkers(MarkerSyncRequest body) =>
            new Request<MarkerSyncResponse>("/fieldtablet/markers/sync", body);

        internal sealed class Request<T> where T : class
        {
            private T _result;
            private string _error;
            private int _done; // set once by the worker thread, read by the game thread

            public Request(string path, object body)
            {
                Task.Run(async () =>
                {
                    try
                    {
                        string json = JsonSerializer.Serialize(body, body.GetType(), Json);
                        string text = await RequestHandler.PostJsonAsync(path, json).ConfigureAwait(false);
                        if (string.IsNullOrEmpty(text))
                        {
                            _error = "empty answer (is the Field Tablet server mod installed?)";
                        }
                        else
                        {
                            _result = JsonSerializer.Deserialize<T>(text, Json);
                            if (_result == null) _error = "unreadable answer";
                        }
                    }
                    catch (Exception ex)
                    {
                        _error = ex.GetBaseException().Message;
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _done, 1);
                    }
                });
            }

            public bool IsDone => Volatile.Read(ref _done) == 1;

            /// <summary>The answer, or null with <paramref name="error"/> set. Only valid once <see cref="IsDone"/>.</summary>
            public T Result(out string error)
            {
                error = _error;
                return _error == null ? _result : null;
            }
        }
    }
}
