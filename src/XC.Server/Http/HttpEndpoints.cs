#nullable enable
using System;
using System.IO;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using XC.Protocol;
using XC.Protocol.Models;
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

        /// <summary>Name of the rate limiting policy for shared map uploads and downloads.</summary>
        public const string MapTransferPolicy = "map-transfer";

        private const int MapTransferPermitsPerMinute = 30;
        private const int UploadChunkBytes = 81920;

        /// <summary>Registers the per-IP rate limiters used by REST endpoints.</summary>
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
                        PermitLimit = Math.Max(1, perMinute),
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
                });
                limiter.AddPolicy(MapTransferPolicy, context =>
                {
                    string ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = MapTransferPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
                });
            });
        }

        /// <summary>Maps GET /status, POST /rooms, GET /rooms, GET /rooms/{code}, POST /quickplay and PUT/GET /maps/{hash}.</summary>
        public static IEndpointRouteBuilder MapXcEndpoints(this IEndpointRouteBuilder app)
        {
            app.MapGet("/status", GetStatusAsync);
            app.MapPost("/rooms", CreateRoomAsync).RequireRateLimiting(RoomCreationPolicy);
            app.MapGet("/rooms", (ServerHub hub) => Results.Ok(hub.GetPublicRooms()));
            app.MapPut("/maps/{hash}", UploadMapAsync).RequireRateLimiting(MapTransferPolicy);
            app.MapGet("/maps/{hash}", (string hash, ServerHub hub) =>
            {
                if (!LevelRef.IsValidCustomHash(hash))
                {
                    return Results.NotFound();
                }

                byte[]? data = hub.GetSharedMap(hash);
                return data == null ? Results.NotFound() : Results.File(data, "application/zip", hash.ToUpperInvariant() + ".zip");
            }).RequireRateLimiting(MapTransferPolicy);
            app.MapPost("/quickplay", QuickPlayAsync).RequireRateLimiting(RoomCreationPolicy);
            app.MapGet("/rooms/{code}", (string code, ServerHub hub) =>
            {
                RoomSummary? summary = hub.GetRoomSummary(code);
                return summary == null ? Results.NotFound() : Results.Ok(summary);
            });
            return app;
        }

        private static async Task<IResult> GetStatusAsync(ServerHub hub, UdpTransport transport, IOptions<XcServerOptions> options)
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
        private static async Task<IResult> UploadMapAsync(string hash, string? token, HttpContext context, ServerHub hub)
        {
            // Authenticate the upload token before allocating or reading any request body bytes.
            if (string.IsNullOrEmpty(token) || !hub.IsValidSharedMapUpload(hash, token))
            {
                return Results.BadRequest();
            }

            long maxBytes = hub.MaxSharedMapBytes;
            HttpRequest request = context.Request;
            if (request.ContentLength > maxBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            // Lift Kestrel's default ~28.6 MB cap only for authenticated map uploads up to MaxSharedMapBytes.
            IHttpMaxRequestBodySizeFeature? bodyLimit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (bodyLimit != null && !bodyLimit.IsReadOnly)
            {
                bodyLimit.MaxRequestBodySize = maxBytes;
            }

            int initialCapacity = request.ContentLength is long known && known > 0 && known <= int.MaxValue ? (int)known : UploadChunkBytes;
            using var body = new MemoryStream(initialCapacity);
            var buffer = new byte[UploadChunkBytes];
            int read;
            while ((read = await request.Body.ReadAsync(buffer, 0, buffer.Length, context.RequestAborted)) > 0)
            {
                body.Write(buffer, 0, read);
                if (body.Length > maxBytes)
                {
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                }
            }

            return hub.AcceptSharedMap(hash, token, body.ToArray()) ? Results.NoContent() : Results.BadRequest();
        }

        /// <summary>POST /quickplay?difficulties=&lt;mask&gt; → code of an open Quick Play room.</summary>
        private static async Task<IResult> QuickPlayAsync(int? difficulties, ServerHub hub, UdpTransport transport, IOptions<XcServerOptions> options)
        {
            int rawMask = difficulties ?? 0;
            DifficultyMask mask = (DifficultyMask)(rawMask & (int)DifficultyMask.All);
            string? code = hub.FindQuickPlayRoom(mask);
            if (code == null)
            {
                return Results.Problem("Server is full.", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            int udpPort = await transport.Started;
            return Results.Ok(new { code, udpPort = options.Value.GetPublicUdpPort(udpPort) });
        }

        private static async Task<IResult> CreateRoomAsync(ServerHub hub, UdpTransport transport, IOptions<XcServerOptions> options)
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
