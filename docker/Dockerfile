FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY HawkNet/HawkNet.csproj HawkNet/
COPY HawkNet.CommandLine/HawkNet.CommandLine.csproj HawkNet.CommandLine/
RUN dotnet restore HawkNet.CommandLine/HawkNet.CommandLine.csproj
COPY HawkNet/ HawkNet/
COPY HawkNet.CommandLine/ HawkNet.CommandLine/
RUN dotnet publish HawkNet.CommandLine/HawkNet.CommandLine.csproj \
    --configuration Release --no-restore --no-self-contained --output /publish

FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY --from=build /publish/ ./
COPY docker/config/game-server.example.json ./Config/game-server.json
USER app
EXPOSE 7777/tcp
# ServerCliRunner handles Ctrl+C to shut down the game host.
STOPSIGNAL SIGINT
ENTRYPOINT ["dotnet", "HawkNet.CommandLine.dll"]
CMD ["server", "--bind", "0.0.0.0", "--port", "7777"]
