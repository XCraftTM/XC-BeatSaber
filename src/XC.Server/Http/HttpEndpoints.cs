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

        /// <summary>Maps GET /status, POST /rooms, GET /rooms, GET /rooms/{code} and POST /quickplay.</summary>
        public static IEndpointRouteBuilder MapXcEndpoints(this IEndpointRouteBuilder app)
        {
            app.MapGet("/status", GetStatusAsync);
            app.MapPost("/rooms", CreateRoomAsync).RequireRateLimiting(RoomCreationPolicy);
            app.MapGet("/rooms", (ServerHub hub) => Results.Ok(hub.GetPublicRooms()));
            app.MapPut("/maps/{hash}", UploadMapAsync);
            app.MapGet("/maps/{hash}", (string hash, ServerHub hub) =>
            {
                byte[]? data = hub.GetSharedMap(hash);
                return data == null ? Results.NotFound() : Results.File(data, "application/zip", hash + ".zip");
            });
            app.MapPost("/quickplay", QuickPlayAsync).RequireRateLimiting(RoomCreationPolicy);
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

        /// <summary>PUT /maps/{hash}?token=…: a player uploads a map the server asked for (one-time token).</summary>
        private static async System.Threading.Tasks.Task<IResult> UploadMapAsync(string hash, string? token, HttpRequest request, ServerHub hub)
        {
            if (string.IsNullOrEmpty(token) || request.ContentLength > hub.MaxSharedMapBytes)
            {
                return Results.BadRequest();
            }

            using var body = new System.IO.MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await request.Body.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                body.Write(buffer, 0, read);
                if (body.Length > hub.MaxSharedMapBytes)
                {
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                }
            }

            return hub.AcceptSharedMap(hash, token, body.ToArray()) ? Results.NoContent() : Results.BadRequest();
        }

        /// <summary>POST /quickplay?difficulties=&lt;mask&gt; → code of an open Quick Play room.</summary>
        private static async System.Threading.Tasks.Task<IResult> QuickPlayAsync(int? difficulties, ServerHub hub, UdpTransport transport, IOptions<XcServerOptions> options)
        {
            string? code = hub.FindQuickPlayRoom((XC.Protocol.Models.DifficultyMask)(byte)(difficulties ?? 0));
            if (code == null)
            {
                return Results.Problem("Server is full.", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            int udpPort = await transport.Started;
            return Results.Ok(new { code, udpPort = options.Value.GetPublicUdpPort(udpPort) });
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
