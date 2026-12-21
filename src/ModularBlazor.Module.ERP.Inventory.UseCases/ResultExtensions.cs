namespace ModularBlazor.Module.ERP.Inventory.UseCases;

public static class ResultExtensions
{
    /// <summary>A failed result as another result: same status, same messages.</summary>
    public static Result<TTo> As<TFrom, TTo>(this Result<TFrom> failure) => failure.Status switch
    {
        ResultStatus.Forbidden => Result<TTo>.Forbidden([.. failure.Errors]),
        ResultStatus.NotFound => Result<TTo>.NotFound([.. failure.Errors]),
        ResultStatus.Conflict => Result<TTo>.Conflict([.. failure.Errors]),
        ResultStatus.Unauthorized => Result<TTo>.Unauthorized([.. failure.Errors]),
        ResultStatus.Invalid => Result<TTo>.Invalid([.. failure.ValidationErrors]),
        ResultStatus.Unavailable => Result<TTo>.Unavailable([.. failure.Errors]),
        ResultStatus.Ok => throw new InvalidOperationException("Only a failed result converts."),
        _ => Result<TTo>.Error(new ErrorList([.. failure.Errors]))
    };
}
