using System;
using System.Collections.Generic;

namespace ExpenseTracker.Contracts
{
    public enum PendingOperation
    {
        None = 0,
        Upsert = 1,
        Delete = 2
    }

    public sealed class ExpenseItemDto
    {
        public ExpenseItemDto()
        {
        }

        public ExpenseItemDto(
            Guid id,
            string userId,
            decimal amount,
            string currency,
            string category,
            string note,
            DateTimeOffset spentAtUtc,
            DateTimeOffset updatedAtUtc,
            bool isDeleted,
            string clientMutationId)
        {
            Id = id;
            UserId = userId;
            Amount = amount;
            Currency = currency;
            Category = category;
            Note = note;
            SpentAtUtc = spentAtUtc;
            UpdatedAtUtc = updatedAtUtc;
            IsDeleted = isDeleted;
            ClientMutationId = clientMutationId;
        }

        public Guid Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public DateTimeOffset SpentAtUtc { get; set; }
        public DateTimeOffset UpdatedAtUtc { get; set; }
        public bool IsDeleted { get; set; }
        public string ClientMutationId { get; set; } = string.Empty;
    }

    public sealed class ExpenseUpsertDto
    {
        public ExpenseUpsertDto()
        {
        }

        public ExpenseUpsertDto(
            Guid id,
            decimal amount,
            string currency,
            string category,
            string note,
            DateTimeOffset spentAtUtc,
            DateTimeOffset updatedAtUtc,
            string clientMutationId)
        {
            Id = id;
            Amount = amount;
            Currency = currency;
            Category = category;
            Note = note;
            SpentAtUtc = spentAtUtc;
            UpdatedAtUtc = updatedAtUtc;
            ClientMutationId = clientMutationId;
        }

        public Guid Id { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public DateTimeOffset SpentAtUtc { get; set; }
        public DateTimeOffset UpdatedAtUtc { get; set; }
        public string ClientMutationId { get; set; } = string.Empty;
    }

    public sealed class ExpenseDeleteDto
    {
        public ExpenseDeleteDto()
        {
        }

        public ExpenseDeleteDto(
            Guid id,
            DateTimeOffset updatedAtUtc,
            string clientMutationId)
        {
            Id = id;
            UpdatedAtUtc = updatedAtUtc;
            ClientMutationId = clientMutationId;
        }

        public Guid Id { get; set; }
        public DateTimeOffset UpdatedAtUtc { get; set; }
        public string ClientMutationId { get; set; } = string.Empty;
    }

    public sealed class SyncRequestDto
    {
        public SyncRequestDto()
        {
        }

        public SyncRequestDto(
            string userId,
            DateTimeOffset? sinceUtc,
            IEnumerable<ExpenseUpsertDto> upserts,
            IEnumerable<ExpenseDeleteDto> deletes)
        {
            UserId = userId;
            SinceUtc = sinceUtc;
            Upserts = upserts == null
                ? new List<ExpenseUpsertDto>()
                : new List<ExpenseUpsertDto>(upserts);
            Deletes = deletes == null
                ? new List<ExpenseDeleteDto>()
                : new List<ExpenseDeleteDto>(deletes);
        }

        public string UserId { get; set; } = string.Empty;
        public DateTimeOffset? SinceUtc { get; set; }
        public List<ExpenseUpsertDto> Upserts { get; set; } = new List<ExpenseUpsertDto>();
        public List<ExpenseDeleteDto> Deletes { get; set; } = new List<ExpenseDeleteDto>();
    }

    public sealed class SyncConflictDto
    {
        public SyncConflictDto()
        {
        }

        public SyncConflictDto(Guid expenseId, string reason, DateTimeOffset currentUpdatedAtUtc)
        {
            ExpenseId = expenseId;
            Reason = reason;
            CurrentUpdatedAtUtc = currentUpdatedAtUtc;
        }

        public Guid ExpenseId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public DateTimeOffset CurrentUpdatedAtUtc { get; set; }
    }

    public sealed class SyncResponseDto
    {
        public SyncResponseDto()
        {
        }

        public SyncResponseDto(
            DateTimeOffset serverTimestampUtc,
            IEnumerable<ExpenseItemDto> changes,
            IEnumerable<SyncConflictDto> conflicts)
        {
            ServerTimestampUtc = serverTimestampUtc;
            Changes = changes == null
                ? new List<ExpenseItemDto>()
                : new List<ExpenseItemDto>(changes);
            Conflicts = conflicts == null
                ? new List<SyncConflictDto>()
                : new List<SyncConflictDto>(conflicts);
        }

        public DateTimeOffset ServerTimestampUtc { get; set; }
        public List<ExpenseItemDto> Changes { get; set; } = new List<ExpenseItemDto>();
        public List<SyncConflictDto> Conflicts { get; set; } = new List<SyncConflictDto>();
    }
}
