FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY CampusFind/CampusFind.csproj CampusFind/
RUN dotnet restore CampusFind/CampusFind.csproj
COPY CampusFind/ CampusFind/
RUN dotnet publish CampusFind/CampusFind.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "CampusFind.dll"]
