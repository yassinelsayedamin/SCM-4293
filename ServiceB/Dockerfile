
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["ServiceB.csproj", "./"]
RUN dotnet restore "ServiceB.csproj"

COPY . .
RUN dotnet publish "ServiceB.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5099

EXPOSE 5099

ENTRYPOINT ["dotnet", "ServiceB.dll"]
