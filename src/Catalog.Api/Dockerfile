# 1. Derleme: SDK imajı büyüktür, yalnızca bu adımda kullanılır
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Önce yalnızca proje dosyası: paketler değişmedikçe restore önbellekten gelir
COPY src/Catalog.Api/Catalog.Api.csproj src/Catalog.Api/
RUN dotnet restore src/Catalog.Api/Catalog.Api.csproj

COPY src/Catalog.Api/ src/Catalog.Api/
RUN dotnet publish src/Catalog.Api/Catalog.Api.csproj -c Release -o /app --no-restore

# 2. Çalıştırma: yalnızca ASP.NET çalışma zamanı ve derlenmiş uygulama
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Catalog.Api.dll"]
