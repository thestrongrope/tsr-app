#!/bin/sh
# Run only inside the "selftest" stage of the Dockerfile (BusyBox sh, nc and grep; nginx already started on port 80).
# Asks the account host's server for each old address. check <address> [page]: it must answer 302 to that page of the web app,
# or to the web app's first page when none is given. A page that starts with https:// is a whole address on another host.
set -eu

check() {
    case "${2:-}" in
        https://*) want="Location: $2" ;;
        *) want="Location: https://app.thestrongrope.com/${2:-}" ;;
    esac
    answer=$({ printf 'GET %s HTTP/1.0\r\nHost: account.thestrongrope.com\r\n\r\n' "$1"; sleep 0; } | nc -w 5 127.0.0.1 80 | tr -d '\r')
    if ! echo "$answer" | head -n 1 | grep -q '^HTTP/1.1 302 ' || ! echo "$answer" | grep -qxF "$want"; then
        echo "SELFTEST FAILED: $1 did not answer 302 with: $want"
        echo "$answer"
        exit 1
    fi
    echo "ok $1"
}

# The links shared today.
check /join/ABC123 '#/join/ABC123'
check /mcq/ABC123 '#/mcq/ABC123'
check '/guide.php?guide=abuzar' '#/guide.php?guide=abuzar'

# The links PHP's website shared before those, and still forwarded.
check '/?c=ABC123' '#/join/ABC123'
check '/index.php?c=ABC123&fbclid=x' '#/join/ABC123'
check '/join.php?c=ABC123' '#/join/ABC123'
check '/?sq=ABC123' '#/mcq/ABC123'
check '/?utm_source=x&sq=ABC123' '#/mcq/ABC123'
check '/mcq.php?sq=ABC123' '#/mcq/ABC123'
check '/spot_quiz.php?sq=ABC123' '#/mcq/ABC123'
check '/link.php?c=ABC123' '#/link/ABC123'
check '/?guide=abu-zar' '#/guide.php?guide=abu-zar'
check '/?register=class' '#/class-registration'
check '/?student-profile' '#/class-registration'
check /tsr_class.php '#/class-registration'

# The book the level 4 guide links to, on the content host. The browser keeps the section after the "#".
check /syllabus/tehzeeb/ 'https://content.thestrongrope.com/syllabus/tehzeeb/'
check /syllabus/tehzeeb 'https://content.thestrongrope.com/syllabus/tehzeeb/'
check /syllabus/tehzeeb/index.html 'https://content.thestrongrope.com/syllabus/tehzeeb/'
check /syllabus/tehzeebx/

# Not a link: a code of another shape, a code on another page, and every other address.
check '/?c=a/../b'
check '/?c=ABC%0d%0aX'
check '/?abc=ABC123'
check '/reports.php?c=ABC123'
check '/?c=ABC123456789012345678901234567890123'
check /
check /class_sessions.php

# The web app may not be shown in another site's frame (the Allow page of the connector), for each kind of address it serves.
for path in / /index.html /version.json /any-page; do
    answer=$({ printf 'GET %s HTTP/1.0\r\nHost: app.thestrongrope.com\r\n\r\n' "$path"; sleep 0; } | nc -w 5 127.0.0.1 80 | tr -d '\r')
    if ! echo "$answer" | grep -qxF "Content-Security-Policy: frame-ancestors 'none'" || ! echo "$answer" | grep -qxF 'X-Frame-Options: DENY'; then
        echo "SELFTEST FAILED: $path may be shown in a frame"
        echo "$answer"
        exit 1
    fi
    echo "ok $path refuses frames"
done
# A quiz link on the web app's own host goes on to the same page after the "#".
for path in /quiz/3 /quiz/3/1 /quiz/3/rules /quiz/3/winners; do
    answer=$({ printf 'GET %s HTTP/1.0\r\nHost: app.thestrongrope.com\r\n\r\n' "$path"; sleep 0; } | nc -w 5 127.0.0.1 80 | tr -d '\r')
    if ! echo "$answer" | head -n 1 | grep -q '^HTTP/1.1 302 ' || ! echo "$answer" | grep -q "^Location: .*/#$path$"; then
        echo "SELFTEST FAILED: $path did not go on to the web app"
        echo "$answer"
        exit 1
    fi
    echo "ok $path"
done
echo "all addresses answered as expected"
