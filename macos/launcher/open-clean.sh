#!/bin/sh
# A development shell may point DOTNET_ROOT at a Mac SDK, hiding the Windows runtime.
set -eu
exec /usr/bin/env -i HOME="$HOME" USER="$USER" LOGNAME="$USER" \
    PATH='/usr/bin:/bin:/usr/sbin:/sbin' LANG='en_US.UTF-8' TMPDIR="$TMPDIR" \
    /usr/bin/open -a /Applications/XIVLauncherCN.Core.app
