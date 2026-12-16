
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["ServiceA.csproj", "./"]
RUN dotnet restore "ServiceA.csproj"

COPY . .
RUN dotnet publish "ServiceA.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV SERVICEB_GRPC_URL=http://serviceb:5099

EXPOSE 8080

ENTRYPOINT ["dotnet", "ServiceA.dll"]
