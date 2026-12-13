#!/usr/bin/env bash
# Restore a copy of the manifest against the specified local file feed only.
set -euo pipefail
if (($# < 4 || $# > 6)); then echo 'usage: ZIP FEED WORK REPORTS [clean|resume] [TIMEOUT_SECONDS]' >&2; exit 2; fi
ZIP=$(realpath "$1"); FEED=$(realpath "$2"); WORK=$(realpath "$3"); REPORTS=$(realpath "$4")
mode=${5:-clean}; seconds=${6:-240}
[[ -f $ZIP && -d $FEED && -d $WORK && -d $REPORTS && $seconds =~ ^[1-9][0-9]*$ ]] || exit 2
case "$mode" in
    clean) [[ ! -e "$WORK/packages" ]] || { echo 'clean mode requires empty cache' >&2; exit 2; } ;;
    resume) [[ -d "$WORK/packages" ]] || exit 2 ;;
    *) exit 2 ;;
esac
round=$(mktemp -d "$WORK/round.XXXXXX")
unzip -p "$ZIP" SemBackDotNet10/SemBackDotNet10.csproj > "$round/SemBackDotNet10.csproj"
printf '%s\n' '<configuration><packageSources><clear/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>' > "$round/NuGet.Config"
cd "$round"
rc=0
DOTNET_CLI_HOME="$round/home" NUGET_HTTP_CACHE_PATH="$round/http" NUGET_CERT_REVOCATION_MODE=offline \
DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 timeout -k 5 "$seconds" \
    env -u NUGET_FALLBACK_PACKAGES dotnet restore SemBackDotNet10.csproj --configfile NuGet.Config --source "$FEED" --packages "$WORK/packages" \
    --no-http-cache -p:NuGetAudit=false -p:RestoreFallbackFolders= -p:RestoreAdditionalProjectFallbackFolders= \
    > "$REPORTS/Stage100.$mode.log" 2>&1 || rc=$?
printf '%s\n' "$rc" > "$REPORTS/Stage100.$mode.exit"
exit "$rc"
