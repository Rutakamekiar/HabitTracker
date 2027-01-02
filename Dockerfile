# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy the project files. The image does not need the tests, so the solution is not restored
COPY HabitTracker.Api/HabitTracker.Api.csproj ./HabitTracker.Api/
COPY HabitTracker.Application/HabitTracker.Application.csproj ./HabitTracker.Application/
COPY HabitTracker.Domain/HabitTracker.Domain.csproj ./HabitTracker.Domain/
COPY HabitTracker.Infrastructure/HabitTracker.Infrastructure.csproj ./HabitTracker.Infrastructure/

# Restore NuGet packages
RUN dotnet restore HabitTracker.Api/HabitTracker.Api.csproj

# Copy all files
COPY . .

# Build and publish the API project
WORKDIR /src/HabitTracker.Api
RUN dotnet publish -c Release -o /app/publish

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Pull the latest CA bundle (drops revoked/compromised intermediates such as eMudhra)
RUN apt-get update \
    && apt-get install -y --no-install-recommends --only-upgrade ca-certificates \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

EXPOSE 80
ENTRYPOINT ["dotnet", "HabitTracker.Api.dll"]
