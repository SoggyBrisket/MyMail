#!/bin/bash
# Builds the folder that gets zipped for running on a normal Windows PC.
set -e
P=$PWD/pack/MyMail-memory-test-2
mkdir -p "$P/apps" "$P/scripts"
(cd wpf && dotnet publish -c Release -o "$P/apps/wpf")
python3 tools/make_mail.py "$P/data"
cp tools/measure.ps1 tools/run-all.ps1 "$P/scripts/"
cp pc/run-test.bat "$P/"
find "$P/apps" \( -name '*.pdb' -o -name '*.xml' \) -delete
