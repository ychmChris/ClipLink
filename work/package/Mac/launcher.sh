#!/bin/sh
resources="$(dirname "$0")/../Resources"
exec /usr/bin/osascript -l JavaScript "$resources/Window.js" "$resources"
