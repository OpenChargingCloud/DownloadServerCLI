#!/bin/bash
#
# Maintainer helper: pull this repository, move EVERY submodule to the tip of
# its own master branch (overriding the pinned gitlinks, which marks the tree
# dirty until the new gitlinks are committed), and build the solution.
#
# To build the tested, pinned gitlinks instead, run:
#   git pull --ff-only && git submodule update --init --recursive && dotnet build DownloadServerCLI.slnx

set -e

cd "$(dirname "$0")"

git pull --ff-only
git submodule update --init --recursive
git submodule foreach git checkout master
git submodule foreach git pull
#dotnet build DownloadServerCLI.slnx --configuration Release
dotnet build DownloadServerCLI.slnx
