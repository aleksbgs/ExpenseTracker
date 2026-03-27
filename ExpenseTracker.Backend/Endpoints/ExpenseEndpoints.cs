using ExpenseTracker.Backend.Data;
using ExpenseTracker.Backend.Services;
using ExpenseTracker.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Backend.Endpoints;

public static class ExpenseEndpoints
{
    public static IEndpointRouteBuilder MapExpenseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1").WithTags("expenses").RequireAuthorization();

        group.MapGet("/health", () => Results.Ok(new
        {
            status = "ok",
            service = "expense-tracker-backend",
            timestampUtc = DateTimeOffset.UtcNow
        })).AllowAnonymous();

        group.MapGet("/expenses", GetExpensesAsync);
        group.MapPost("/expenses/upsert", UpsertExpenseAsync);
        group.MapPost("/expenses/delete", DeleteExpenseAsync);
        group.MapPost("/sync", SyncAsync);

        return app;
    }

    private static async Task<IResult> GetExpensesAsync(
        [FromQuery] string userId,
        ExpenseDbContext dbContext,
        CancellationToken cancellationToken,
        [FromQuery] bool? includeDeleted)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.BadRequest(new { error = "Query parameter 'userId' is required." });
        }

        var normalizedUserId = userId.Trim();

        var query = dbContext.Expenses
            .AsNoTracking()
            .Where(x => x.UserId == normalizedUserId);

        if (includeDeleted is not true)
        {
            query = query.Where(x => !x.IsDeleted);
        }

        var expenses = await query.ToListAsync(cancellationToken);

        return Results.Ok(
            expenses
                .OrderByDescending(x => x.SpentAtUtc)
                .ThenByDescending(x => x.UpdatedAtUtc)
                .Select(SyncEngine.ToContract));
    }

    private static async Task<IResult> UpsertExpenseAsync(
        [FromBody] SingleExpenseCommandRequest request,
        ISyncEngine syncEngine,
        CancellationToken cancellationToken)
    {
        var upsert = new ExpenseUpsertDto(
            request.Expense.Id,
            request.Expense.Amount,
            request.Expense.Currency,
            request.Expense.Category,
            request.Expense.Note,
            request.Expense.SpentAtUtc,
            request.Expense.UpdatedAtUtc,
            request.Expense.ClientMutationId);

        var syncRequest = new SyncRequestDto(
            request.UserId,
            request.SinceUtc,
            [upsert],
            []);

        var response = await syncEngine.SyncAsync(syncRequest, cancellationToken);
        return Results.Ok(response);
    }

    private static async Task<IResult> DeleteExpenseAsync(
        [FromBody] SingleExpenseDeleteCommandRequest request,
        ISyncEngine syncEngine,
        CancellationToken cancellationToken)
    {
        var deletion = new ExpenseDeleteDto(
            request.ExpenseId,
            request.UpdatedAtUtc,
            request.ClientMutationId);

        var syncRequest = new SyncRequestDto(
            request.UserId,
            request.SinceUtc,
            [],
            [deletion]);

        var response = await syncEngine.SyncAsync(syncRequest, cancellationToken);
        return Results.Ok(response);
    }

    private static async Task<IResult> SyncAsync(
        [FromBody] SyncRequestDto request,
        ISyncEngine syncEngine,
        CancellationToken cancellationToken)
    {
        var response = await syncEngine.SyncAsync(request, cancellationToken);
        return Results.Ok(response);
    }

    public sealed record SingleExpenseCommandRequest(
        string UserId,
        DateTimeOffset? SinceUtc,
        ExpenseItemDto Expense);

    public sealed record SingleExpenseDeleteCommandRequest(
        string UserId,
        DateTimeOffset? SinceUtc,
        Guid ExpenseId,
        DateTimeOffset UpdatedAtUtc,
        string ClientMutationId);
}
