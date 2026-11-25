#nullable enable
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using XC.Server.Configuration;
using XC.Server.Http;
using XC.Server.Hub;
using XC.Server.Time;
using XC.Server.Transport;

namespace XC.Server
{
    /// <summary>Entry point: wires up DI, REST endpoints and the UDP transport.</summary>
    public static class Program
    {
        /// <summary>Starts the server.</summary>
        public static void Main(string[] args)
        {
            WebApplication app = Build(args);
            app.Run();
        }

        /// <summary>Builds the application (separate from Main so tests can host it).</summary>
        public static WebApplication Build(string[] args)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.Configure<XcServerOptions>(builder.Configuration.GetSection(XcServerOptions.SectionName));

            builder.Services.AddSingleton<IServerClock, SystemServerClock>();
            builder.Services.AddSingleton<UdpTransport>();
            builder.Services.AddSingleton<IPacketSink>(sp => sp.GetRequiredService<UdpTransport>());
            builder.Services.AddHostedService(sp => sp.GetRequiredService<UdpTransport>());
            builder.Services.AddSingleton<ServerHub>();
            builder.Services.AddXcRateLimiting();

            WebApplication app = builder.Build();

            var options = builder.Configuration.GetSection(XcServerOptions.SectionName).Get<XcServerOptions>() ?? new XcServerOptions();
            if (options.TrustForwardedHeaders)
            {
                var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };

                // The reverse proxy runs in another Docker network, so its address is not known in advance.
                forwarded.KnownIPNetworks.Clear();
                forwarded.KnownProxies.Clear();
                app.UseForwardedHeaders(forwarded);
            }

            app.UseRateLimiter();
            app.MapXcEndpoints();
            return app;
        }
    }
}
