# Uses the .NET SDK and package cache that KeeForge-X keeps, so nothing extra is installed on the Mac. Run: . ./env.sh
_sdk="${SIDEGRIPX_DOTNET:-$HOME/Documents/KeeForge-X}"
export DOTNET_ROOT="$_sdk/.dotnet" NUGET_PACKAGES="$_sdk/.nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export PATH="$DOTNET_ROOT:$PATH"
unset _sdk
