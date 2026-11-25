#nullable enable
using System;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using XC.Protocol;
using XC.Server.Configuration;
using XC.Server.Hub;
using XC.Server.Transport;

namespace XC.Server.Http
{
    /// <summary>
    /// REST endpoints (docs/protocol.md#rest). Everything real-time runs over UDP.
    /// </summary>
    public static class HttpEndpoints
    {
        /// <summary>Name of the rate limiting policy for room creation.</summary>
        public const string RoomCreationPolicy = "room-creation";

        /// <summary>Registers the per-IP rate limiter used by POST /rooms.</summary>
        public static IServiceCollection AddXcRateLimiting(this IServiceCollection services)
        {
            return services.AddRateLimiter(limiter =>
            {
                limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                limiter.AddPolicy(RoomCreationPolicy, context =>
                {
                    int perMinute = context.RequestServices.GetRequiredService<IOptions<XcServerOptions>>().Value.RoomCreationsPerMinute;
                    string ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = perMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
                });
            });
        }

        /// <summary>Maps GET /status, POST /rooms and GET /rooms/{code}.</summary>
        public static IEndpointRouteBuilder MapXcEndpoints(this IEndpointRouteBuilder app)
        {
            app.MapGet("/status", GetStatusAsync);
            app.MapPost("/rooms", CreateRoomAsync).RequireRateLimiting(RoomCreationPolicy);
            app.MapGet("/rooms/{code}", (string code, ServerHub hub) =>
            {
                RoomSummary? summary = hub.GetRoomSummary(code);
                return summary == null ? Results.NotFound() : Results.Ok(summary);
            });
            return app;
        }

        private static async System.Threading.Tasks.Task<IResult> GetStatusAsync(ServerHub hub, UdpTransport transport, IOptions<XcServerOptions> options)
        {
            int udpPort = await transport.Started;
            (int rooms, int players) = hub.GetCounts();
            return Results.Ok(new
            {
                name = "XC.Server",
                version = ServerHub.ServerVersion,
                protocolVersion = ProtocolInfo.ProtocolVersion,
                udpPort = options.Value.GetPublicUdpPort(udpPort),
                rooms,
                players,
            });
        }

        private static async System.Threading.Tasks.Task<IResult> CreateRoomAsync(ServerHub hub, UdpTransport transport, IOptions<XcServerOptions> options)
        {
            CreatedRoom? room = hub.CreateRoom();
            if (room == null)
            {
                return Results.Problem("Server is full.", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            int udpPort = await transport.Started;
            return Results.Created($"/rooms/{room.Code}", new
            {
                code = room.Code,
                hostKey = room.HostKey,
                udpPort = options.Value.GetPublicUdpPort(udpPort),
            });
        }
    }
}
