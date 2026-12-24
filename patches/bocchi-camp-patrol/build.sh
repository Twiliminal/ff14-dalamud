set -eu
cd "$(dirname "$0")"
mkdir -p staged

cp patch Program.cs
dotnet run -p:NuGetAudit=false
cat verify tests party-tests event-tests > Program.cs
dotnet build --no-restore -v:q
"${X64_DOTNET:-dotnet}" bin/Debug/net10.0/p.dll
