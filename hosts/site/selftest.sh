#!/bin/sh
# Run only inside the "selftest" stage of Dockerfile.server (BusyBox sh, nc and grep; nginx already started on port 80).
# check <address> <status> [line]: the answer to GET <address> must have that status and, when a line is given, that exact line
# (a header such as "Location: /articles/" or a line of the body).
set -eu

# Seconds the request side stays open after sending. BusyBox nc leaves when its input ends, and the forward's 502 comes only after
# the 1 s name lookup has failed, so those checks hold the line open.
HOLD=0

check() {
    answer=$({ printf 'GET %s HTTP/1.0\r\nHost: localhost\r\n\r\n' "$1"; sleep "$HOLD"; } | nc -w 5 127.0.0.1 80 | tr -d '\r')
    if ! echo "$answer" | head -n 1 | grep -q "^HTTP/1.1 $2 "; then
        echo "SELFTEST FAILED: $1 did not answer $2"
        echo "$answer"
        exit 1
    fi
    if [ "$#" -ge 3 ] && ! echo "$answer" | grep -qxF "$3"; then
        echo "SELFTEST FAILED: $1 did not answer with the line: $3"
        echo "$answer"
        exit 1
    fi
    echo "ok $1 $2"
}

check /tag/ilm 301 'Location: /articles/?tag=ilm'
check /category/ethics 301 'Location: /articles/?category=ethics'
check /2020/05/12/real-slug 301 'Location: /articles/real-slug/'
check /2020/05/real-slug/ 301 'Location: /articles/real-slug/'
check /feed 302 'Location: /articles/'
check /feed/atom 302 'Location: /articles/'
check /author/someone 301 'Location: /articles/'
check /page/2 301 'Location: /articles/'
check /home 301 'Location: /'
check /articles/importance-reality-awaiting-intezaar-imam-mahdi 301 'Location: /articles/importance-virtue-awaiting-intezaar-imam-mahdi/'
check /articles/importance-reality-awaiting-intezaar-imam-mahdi/ 301 'Location: /articles/importance-virtue-awaiting-intezaar-imam-mahdi/'
check /real-slug 301 'Location: /articles/real-slug/'
check /real-slug/ 301 'Location: /articles/real-slug/'
check /join/ABC123 307 'Location: https://app.thestrongrope.com/join/ABC123'
check '/mcq/q-1_x?a=1' 307 'Location: https://app.thestrongrope.com/mcq/q-1_x?a=1'
check /video-guides/mcq-conduction-guide.mp4 302 'Location: https://content.thestrongrope.com/video-guides/mcq-conduction-guide.mp4'
check /video-guides/other.mp4 404 'stand-in not-found page'
check /classes 302 'Location: /'
check /classes/ 302 'Location: /'
# The retired addresses of the old website go to the home page, and an address with a comma (a bad index entry of the old
# website: "/articles/slug, /articles/slug") goes to the part before the comma.
check /account 301 'Location: /'
check /my-account/ 301 'Location: /'
check /register 301 'Location: /'
check /registration/ 301 'Location: /'
check '/articles/real-slug,%20/articles/real-slug' 301 'Location: /articles/real-slug'
check '/articles/real-slug,/articles/real-slug' 301 'Location: /articles/real-slug'
check '/articles/real-slug%2C' 301 'Location: /articles/real-slug'
check '/real-slug/,/x' 301 'Location: /real-slug/'
check '/,/x' 404 'stand-in not-found page'
check '/a.b,/x' 404 'stand-in not-found page'
check /join/ 404 'stand-in not-found page'
check /join/a/b 404 'stand-in not-found page'
check /.well-known/apple-app-site-association 200 'Content-Type: application/json'
# The Library path is handed to the API. No API runs inside this build, so the proof here is the 502 of a forward that found no
# backend (a served file would be 200, an unknown address 404), also for an address that the comma rule would otherwise redirect.
HOLD=3
check /api/v1/articles 502
check '/api/v1/search?q=a,b' 502
check /api/v1/x,/y 502
HOLD=0

# What exists keeps working; what does not exist is still the site's own 404 page.
check /about/ 200 'stand-in about page'
check /about 301 'Location: /about/'
check /site.css 200 'stand-in stylesheet'
check /articles/real-slug/ 200 'stand-in article'
check /no-such-address 404 'stand-in not-found page'
check /articles/x/ 404 'stand-in not-found page'
check /a/b/c 404 'stand-in not-found page'
