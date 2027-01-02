using System.Text.Json;
using ImobiManager.Api.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ImobiManager.Api.Common;

/// <summary>Converte AppException em ProblemDetails consistente para o frontend.</summary>
public class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (AppException ex)
        {
            context.Response.StatusCode = ex.StatusCode;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = ex.StatusCode,
                Title = ex.Message,
                Detail = ex.Message
            };
            if (ex.Errors is { Count: > 0 })
            {
                problem.Extensions["errors"] = ex.Errors;
            }
            await context.Response.WriteAsync(JsonSerializer.Serialize(problem,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        }
        catch (BadHttpRequestException ex)
        {
            var statusCode = ex.StatusCode == 413 ? 413 : 400;
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                title = statusCode == 413 ? "Requisição muito grande." : "Requisição inválida.",
                status = statusCode
            }));
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogWarning(ex, "Conflito de concorrência otimista");
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                title = "O registro foi alterado por outro usuário. Recarregue e tente novamente.",
                status = 409
            }), context.RequestAborted);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            logger.LogWarning(ex, "Violação de unicidade no banco de dados");
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                title = "Conflito de dados: já existe um registro com os mesmos valores únicos.",
                status = 409
            }), context.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Erro não tratado");
            context.Response.StatusCode = 500;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                title = "Ocorreu um erro interno.",
                status = 500
            }));
        }
    }
}

public static class ExceptionMiddlewareExtensions
{
    public static IApplicationBuilder UseAppExceptions(this IApplicationBuilder app)
        => app.UseMiddleware<ExceptionMiddleware>();
}
