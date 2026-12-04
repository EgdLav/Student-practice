using System.Security.Claims;
using Up321.Contracts;

namespace Up321.Server;

internal static class DirectoryRoutes
{
    public static void Register<TRow, TInput, TKey>(RouteGroupBuilder api, string route, Section section,
        Func<SchoolStore, CancellationToken, Task<List<TRow>>> list,
        Func<TInput, string?> validate,
        Func<SchoolStore, TInput, CancellationToken, Task<int>> add,
        Func<SchoolStore, TKey, TInput, CancellationToken, Task<int>> edit,
        Func<SchoolStore, TKey, CancellationToken, Task<int>> delete)
        where TInput : class where TKey : notnull
    {
        var group = api.MapGroup($"/{route}");
        group.MapGet("", (SchoolStore store, CancellationToken ct) => list(store, ct))
            .AddEndpointFilter(Permission(section, Operation.View));
        Delegate addRecord = async (TInput input, SchoolStore store, CancellationToken ct) =>
        {
            var error = validate(input);
            if (error is not null) return Results.BadRequest(new ApiError(error));
            return await add(store, input, ct) == 1
                ? Results.NoContent()
                : Results.Conflict(new ApiError("Не удалось добавить запись. Проверьте выбранного преподавателя."));
        };
        Delegate editRecord = async (Edit<TKey, TInput> change, SchoolStore store, CancellationToken ct) =>
        {
            if (!ValidKey(change.Key) || change.Input is null)
                return Results.BadRequest(new ApiError("Заполните данные записи."));
            var error = validate(change.Input);
            if (error is not null) return Results.BadRequest(new ApiError(error));
            return await edit(store, change.Key, change.Input, ct) == 1
                ? Results.NoContent()
                : Results.Conflict(new ApiError("Запись изменилась или выбранный преподаватель недоступен. Обновите список."));
        };
        Delegate deleteRecord = async ([Microsoft.AspNetCore.Mvc.FromBody] TKey key, SchoolStore store, CancellationToken ct) =>
        {
            if (!ValidKey(key)) return Results.BadRequest(new ApiError("Выберите запись для удаления."));
            return await delete(store, key, ct) == 1 ? Results.NoContent()
                : Results.NotFound(new ApiError("Запись уже удалена. Обновите список."));
        };
        group.MapPost("/add", addRecord).AddEndpointFilter(Permission(section, Operation.Add));
        group.MapPost("/edit", editRecord).AddEndpointFilter(Permission(section, Operation.Edit));
        group.MapPost("/delete", deleteRecord).AddEndpointFilter(Permission(section, Operation.Delete));
    }

    private static bool ValidKey<TKey>(TKey key) => key switch
    {
        int id => id > 0,
        ExamKey exam => exam.Date != default && exam.StudentId > 0 && exam.SubjectCode > 0,
        _ => false
    };

    public static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> Permission(
        Section section, Operation operation) => (context, next) =>
    {
        var role = context.HttpContext.User.FindFirstValue(ClaimTypes.Role);
        return Roles.Allows(role, section, operation)
            ? next(context)
            : ValueTask.FromResult<object?>(Results.Json(new ApiError("Недостаточно прав для этой операции."), statusCode: 403));
    };
}

