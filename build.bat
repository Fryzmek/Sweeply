@echo off
dotnet publish src\Sweeply.App\Sweeply.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
pause
