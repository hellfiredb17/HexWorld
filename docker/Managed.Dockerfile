FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY HawkNet/ HawkNet/
COPY HawkNet.Backend/ HawkNet.Backend/
COPY HawkNet.CommandLine/ HawkNet.CommandLine/
COPY ClanIronSim/ ClanIronSim/
COPY ClanIronSim.HawkNet/ ClanIronSim.HawkNet/
COPY ClanIronSim.CommandLine/ ClanIronSim.CommandLine/
RUN dotnet publish ClanIronSim.CommandLine/ClanIronSim.CommandLine.csproj \
    --configuration Release --no-self-contained --output /publish

FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
RUN mkdir /operator /data && chown app:app /data
COPY --from=build /publish/ ./
COPY docker/config/clan-server.json ./Config/game-server.json
USER app
ENTRYPOINT ["dotnet", "ClanIronSim.CommandLine.dll", "managed", "/operator/operator.json", "/app/Config/game-server.json", "/data"]
CMD ["list"]
