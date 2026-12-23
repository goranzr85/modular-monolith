using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Common;
using Modular.Customers.Models;

namespace Modular.Customers.UseCases.List;

internal sealed record ListCustomersQuery(int? Page, int? PageSize, string? Search);

internal sealed record CustomerListItem(Guid Id, string FirstName, string? MiddleName, string LastName, string Email, string? Phone);

internal sealed class ListCustomersQueryHandler
{
    private readonly CustomerDbContext _customerDbContext;

    public ListCustomersQueryHandler(CustomerDbContext customerDbContext)
    {
        _customerDbContext = customerDbContext;
    }

    public async Task<ErrorOr<PagedResult<CustomerListItem>>> Handle(ListCustomersQuery query, CancellationToken cancellationToken)
    {
        ErrorOr<Paging> pagingResult = Paging.Create(query.Page, query.PageSize, query.Search);

        if (pagingResult.IsError)
        {
            return pagingResult.Errors;
        }

        Paging paging = pagingResult.Value;
        IQueryable<Customer> customers = _customerDbContext.Customers.AsNoTracking();

        if (paging.LikePattern is { } pattern)
        {
            customers = customers.Where(c =>
                EF.Functions.ILike(c.FullName.FirstName + " " + c.FullName.LastName, pattern, Paging.LikeEscape)
                || EF.Functions.ILike(c.FullName.FirstName + " " + c.FullName.MiddleName + " " + c.FullName.LastName, pattern, Paging.LikeEscape)
                || EF.Functions.ILike(c.Email, pattern, Paging.LikeEscape));
        }

        int totalCount = await customers.CountAsync(cancellationToken);

        List<CustomerListItem> items = await customers
            .OrderBy(c => c.FullName.LastName)
            .ThenBy(c => c.FullName.FirstName)
            .ThenBy(c => c.Id)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .Select(c => new CustomerListItem(c.Id, c.FullName.FirstName, c.FullName.MiddleName, c.FullName.LastName, c.Email, c.Phone))
            .ToListAsync(cancellationToken);

        return new PagedResult<CustomerListItem>(items, paging.Page, paging.PageSize, totalCount);
    }
}
