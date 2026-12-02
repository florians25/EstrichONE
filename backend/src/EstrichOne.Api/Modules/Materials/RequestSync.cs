using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync.Exports;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Materialanforderung aus der App (offline über die Outbox): <c>materialRequest.create</c> mit Bauakte, Positionen (Artikel aus Lexware Office
/// bzw. Materialstamm oder frei), benötigt bis und Bemerkung. Disponiert und bestellt wird im Büro.
/// </summary>
internal sealed class RequestSync(RequestService service, IUserPermissions permissions, ISystemSettings settings, ICurrentUser currentUser) : ISyncOperationHandler
{
    public IReadOnlyCollection<string> OperationTypes { get; } = ["materialRequest.create", "materialRequestLine.save", "materialRequestLine.delete"];

    public async Task<SyncOperationResult> ApplyAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Orders))
        {
            return SyncOperationResult.Rejected(op.OpId, AppModules.DisabledCode, "Das Modul „Bestellungen“ ist ausgeschaltet.");
        }

        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        if (!rights.Request && !rights.Manage)
        {
            return SyncOperationResult.Rejected(op.OpId, "PERMISSION_DENIED", "Für Materialanforderungen fehlt die Berechtigung.");
        }

        var source = SyncPayload.Read<string>(op.Payload, "source") is "ios" ? "ios" : "android";
        if (op.Type == "materialRequestLine.delete")
        {
            var deleted = await service.DeleteLineAsync(op.EntityId, rights, cancellationToken);
            return deleted.Failure switch
            {
                OrderFailure.None or OrderFailure.NotFound => new SyncOperationResult(op.OpId, SyncOperationStatus.Applied),
                OrderFailure.Forbidden => SyncOperationResult.Rejected(op.OpId, "PERMISSION_DENIED", deleted.Message!),
                _ => SyncOperationResult.Rejected(op.OpId, "LINE_LOCKED", deleted.Message!),
            };
        }

        if (op.Type == "materialRequestLine.save")
        {
            var line = SyncPayload.Value<SaveShoppingLine>(op.Payload, "materialRequestLine") ?? throw new SyncValidationException("Die Zeile ist leer.");
            var stored = await service.SaveLineAsync(op.EntityId, line, rights, source, cancellationToken);
            return stored.Failure switch
            {
                OrderFailure.None => new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: 1),
                OrderFailure.Forbidden => SyncOperationResult.Rejected(op.OpId, "PERMISSION_DENIED", stored.Message!),
                OrderFailure.NotEditable => SyncOperationResult.Rejected(op.OpId, "LINE_LOCKED", stored.Message!),
                _ => throw new SyncValidationException(stored.Message ?? "Ungültige Angaben."),
            };
        }

        if (await service.Db.Set<MaterialRequest>().FindAsync([op.EntityId], cancellationToken) is not null)
        {
            return SyncOperationResult.Rejected(op.OpId, "ID_CONFLICT", "Diese Anforderung gibt es bereits.");
        }

        var payload = op.Payload.DeepClone().AsObject();
        payload["id"] = op.EntityId.ToString();
        payload["lines"] ??= new System.Text.Json.Nodes.JsonArray();
        var request = SyncPayload.Value<SaveMaterialRequisition>(payload, "materialRequest") ?? throw new SyncValidationException("Die Anforderung ist leer.");
        var result = await service.SaveAsync(op.EntityId, request, rights, source, cancellationToken);
        if (result.Value is not { } saved)
        {
            return result.Failure switch
            {
                OrderFailure.Forbidden => SyncOperationResult.Rejected(op.OpId, "PERMISSION_DENIED", result.Message!),
                OrderFailure.NotFound or OrderFailure.NotEditable => SyncOperationResult.Rejected(op.OpId, "ID_CONFLICT", result.Message!),
                _ => throw new SyncValidationException(result.Message ?? "Ungültige Angaben."),
            };
        }

        var response = (await RequestEndpoints.ResponsesAsync(service.Db, [saved], rights, currentUser.UserId, cancellationToken))[0];
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: saved.Version, Entity: SyncPayload.ToNode(response));
    }
}
