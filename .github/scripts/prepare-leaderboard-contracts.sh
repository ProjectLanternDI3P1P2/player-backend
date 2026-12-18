#!/usr/bin/env bash
set -euo pipefail

# Player PR #129 needs the new event before Leaderboard PR #75 can publish 2.1.0.
# Use the pinned source revision only for this PR. Releases still require GitHub Packages.
revision=7f7f5c0677fdcd0d023087746048ace68048d782
workdir=$(mktemp -d)
cd "$workdir"
git init -q
git fetch --depth=1 https://github.com/ProjectLanternDI3P1P2/leaderboard-backend.git "$revision"
git checkout "$revision" -- Leaderboard.Contracts scripts/contracts/Consumer

# Restore the standalone consumer to populate the runner's NuGet cache without
# changing the package sources or version restrictions in Player.
dotnet pack Leaderboard.Contracts -c Release -o "$workdir/packages"
dotnet restore scripts/contracts/Consumer/Consumer.csproj -p:ContractsVersion=2.1.0 \
  --source "$workdir/packages" --source https://api.nuget.org/v3/index.json
