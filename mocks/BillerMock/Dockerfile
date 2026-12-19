# Build
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build

WORKDIR /app

COPY ["mocks/BillerMock/BillerMock.csproj", "mocks/BillerMock/"]
RUN dotnet restore "mocks/BillerMock/BillerMock.csproj"

COPY mocks/BillerMock/ mocks/BillerMock/
RUN dotnet publish "mocks/BillerMock/BillerMock.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

# Run
FROM mcr.microsoft.com/dotnet/aspnet:8.0

WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 8080

ENV ASPNETCORE_HTTP_PORTS=8080

ENTRYPOINT ["dotnet", "BillerMock.dll"]
