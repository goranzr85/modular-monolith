using ErrorOr;
using Microsoft.AspNetCore.Http;


namespace Modular.Common;

public static class ErrorOrExtensions
{
    public static IResult ToResult<T>(this ErrorOr<T> response, Func<T, IResult> onSuccess)
    {
        if (!response.IsError)
        {
            return onSuccess(response.Value);
        }

        return response.FirstError.Type switch
        {
            ErrorType.Validation => Results.Problem(statusCode: 400, title: "Bad Request", detail: response.FirstError.Description),
            ErrorType.NotFound => Results.Problem(statusCode: 404, title: "Not Found", detail: response.FirstError.Description),
            ErrorType.Conflict => Results.Problem(statusCode: 409, title: "Conflict", detail: response.FirstError.Description,
                extensions: response.FirstError.Metadata?.ToDictionary(entry => entry.Key, entry => (object?)entry.Value)),
            ErrorType.Failure => Results.Problem(statusCode: 500, detail: response.FirstError.Description),
            _ => Results.Problem(statusCode: 500, title: "Server Error", detail: "An unexpected error occurred.")
        };

    }

    public static void ThrowIfError<T>(this ErrorOr<T> response)
    {
        if (response.IsError)
        {
            throw new InvalidOperationException($"{response.FirstError.Code}: {response.FirstError.Description}");
        }
    }
}
