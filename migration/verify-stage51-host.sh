#!/usr/bin/env bash
# Strict, local host startup probe. No application settings or real DB credentials.
set -euo pipefail
if [[ $# != 1 || ! -f "$1" ]]; then
    echo 'Usage: bash verify-stage51-host.sh /path/to/SemBackDotNet10.dll' >&2
    exit 2
fi
runner=$(command -v dotnet)
dll=$(realpath -- "$1")
sandbox=$(mktemp -d)
trap 'rm -rf -- "$sandbox"' EXIT
ulimit -c 0
cd "$sandbox"
set +e
timeout 25 env -i PATH="$PATH" HOME="$sandbox" DOTNET_CLI_HOME="$sandbox" \
    DOTNET_ENVIRONMENT=Development ASPNETCORE_ENVIRONMENT=Development \
    ASPNETCORE_URLS=http://127.0.0.1:0 \
    Database__ApplyEfMigrationsOnStartup=false \
    DependencyInjection__DeferValidationInDevelopment=false \
    Application__UseHttpsRedirection=false \
    'ConnectionStrings__DefaultConnection=Server=tcp:127.0.0.1,1;Database=SemBack_Stage51_Offline;Integrated Security=true;Encrypt=true' \
    "$runner" "$dll" > host.log 2>&1
status=$?
set -e
cat host.log
if [[ $status == 124 ]] && grep -Fq 'Now listening on: http://127.0.0.1:' host.log; then
    echo 'PASS: strict development host started on loopback; no HTTP/database assertions performed.'
    exit 0
fi
printf 'FAIL: strict development host did not stay up; exit=%s\n' "$status" >&2
if [[ $status == 0 ]]; then exit 1; fi
exit "$status"
