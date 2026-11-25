# XC.Server image. Build from the repository root:
#   docker build -f src/XC.Server/Dockerfile -t xc-server .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY Directory.Build.props ./
COPY third_party/LiteNetLib/ third_party/LiteNetLib/
COPY src/XC.Protocol/ src/XC.Protocol/
COPY src/XC.Server/ src/XC.Server/
RUN dotnet publish src/XC.Server/XC.Server.csproj -c Release -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
# 5180/tcp = REST (put it behind the reverse proxy), 7650/udp = real-time traffic (open directly).
EXPOSE 5180/tcp
EXPOSE 7650/udp
# The aspnet image ships a non-root user named "app".
USER app
ENTRYPOINT ["dotnet", "XC.Server.dll"]
