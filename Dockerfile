# Use .NET 9 SDK for building
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy project file and restore dependencies
COPY ["CsvProcessorAPI.csproj", "./"]
RUN dotnet restore "CsvProcessorAPI.csproj"

# Copy source code and build
COPY . .
RUN dotnet build "CsvProcessorAPI.csproj" -c Release -o /app/build

# Publish the application
FROM build AS publish
RUN dotnet publish "CsvProcessorAPI.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Use runtime image for final stage
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

# Copy published app
COPY --from=publish /app/publish .

# Set environment to Production
ENV ASPNETCORE_ENVIRONMENT=Production

# Run the application
ENTRYPOINT ["dotnet", "CsvProcessorAPI.dll"]
