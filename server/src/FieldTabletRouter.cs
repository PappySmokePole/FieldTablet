using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Utils;

namespace FieldTablet.Server;

[Injectable(InjectionType.Transient, TypePriority = OnLoadOrder.PostLoad)]
public class FieldTabletLoader(ISptLogger<FieldTabletLoader> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        logger.Success("[Field Tablet] ready: shared map markers and task lookup.");
        return Task.CompletedTask;
    }
}

/// <summary>The two routes the client plugin calls.</summary>
[Injectable]
public class FieldTabletRouter(JsonUtil jsonUtil, HttpResponseUtil http, TabletQuestService quests, MarkerStore markers)
    : StaticRouter(jsonUtil, [
        new RouteAction<QuestRequest>(
            "/fieldtablet/quests",
            (url, info, sessionId, output, ct) => new ValueTask<string>(http.NoBody(quests.GetQuests(sessionId, info.Location ?? "")))),
        new RouteAction<MarkerSyncRequest>(
            "/fieldtablet/markers/sync",
            (url, info, sessionId, output, ct) => new ValueTask<string>(http.NoBody(markers.Sync(info)))),
    ]);
