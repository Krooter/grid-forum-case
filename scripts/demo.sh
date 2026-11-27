#!/usr/bin/env bash
# A walk through the case against the running stack
# (docker compose -f deploy/docker-compose.yml up --build -d).
# Needs curl and jq. Every run uses new usernames, so it can be repeated.
#
#   scripts/demo.sh           run it
#   PAUSE=1 scripts/demo.sh   wait for Enter between the steps
set -euo pipefail

# Everything goes through the API gateway (D-21); the four names say which service answers.
GATEWAY=${FORUM_GATEWAY_URL:-http://localhost:5100}
USERS=$GATEWAY POSTS=$GATEWAY REPORTS=$GATEWAY MODERATION=$GATEWAY
SUPPORT_USER=${FORUM_SUPPORT_USERNAME:-maria}
SUPPORT_PASSWORD=${FORUM_SUPPORT_PASSWORD:-support-local-only}
PASSWORD=demo-password-123
RUN=$(date +%s | tail -c 6)

bold() { printf '\n\033[1m%s\033[0m\n' "$*"; }
note() { printf '   %s\n' "$*"; }
step() { bold "$*"; if [ "${PAUSE:-0}" = 1 ]; then read -r -p "   (Enter) " _; fi; }

# call METHOD URL [TOKEN] [JSON]  ->  prints "<status> <body>"
call() {
  local method=$1 url=$2 token=${3:-} body=${4:-}
  local args=(-s -w '\n%{http_code}' -X "$method" "$url")
  [ -n "$token" ] && args+=(-H "Authorization: Bearer $token")
  [ -n "$body" ] && args+=(-H 'Content-Type: application/json' -d "$body")
  local response; response=$(curl "${args[@]}")
  printf '%s %s' "${response##*$'\n'}" "${response%$'\n'*}"
}
status_of() { printf '%s' "${1%% *}"; }
body_of() { printf '%s' "${1#* }"; }

# JSON bodies are built with jq and kept in a variable: bash 3.2, the one macOS ships, brace-expands
# a literal {"a":1,"b":2} inside a nested command substitution into two arguments.
credentials() { jq -nc --arg u "$1" --arg p "$2" '{username: $u, password: $p}'; }
registration() { jq -nc --arg u "$1" --arg d "$2" --arg p "$3" '{username: $u, displayName: $d, password: $p}'; }
post_body() { jq -nc --arg t "$1" --arg c "$2" '{title: $t, content: $c}'; }

register() { # name "Display Name" -> "id token"
  local name="$1-$RUN" payload response login
  payload=$(registration "$name" "$2" "$PASSWORD")
  call POST "$USERS/users" "" "$payload" >/dev/null
  payload=$(credentials "$name" "$PASSWORD")
  response=$(call POST "$USERS/auth/login" "" "$payload")
  login=$(body_of "$response")
  printf '%s %s' "$(jq -r .user.id <<<"$login")" "$(jq -r .accessToken <<<"$login")"
}

report() { # token reportedUserId postId reason -> "<status> <body>"
  local payload
  payload=$(jq -nc --arg u "$2" --arg p "$3" --arg r "$4" '{reportedUserId: $u, postId: $p, reason: $r}')
  call POST "$REPORTS/reports" "$1" "$payload"
}

decided() { # token reportId -> the report, once the saga has decided it
  local report
  for _ in $(seq 1 100); do
    report=$(body_of "$(call GET "$REPORTS/reports/$2" "$1")")
    [ "$(jq -r .status <<<"$report")" != Pending ] && { printf '%s' "$report"; return; }
    sleep 0.2
  done
  echo "report $2 is still pending after 20 s" >&2; exit 1
}

show_report() { jq -r '"   status: \(.status)\(if .rejectionReason then " (" + .rejectionReason + ")" else "" end)   saga: \([.saga.history[].to] | join(" -> "))"' <<<"$1"; }

count_of() { body_of "$(call GET "$REPORTS/reported-users/$1" "$SUPPORT_TOKEN")" | jq -r '.acceptedReports // 0'; }

bold "Waiting for the gateway and the four services behind it"
for _ in $(seq 1 60); do curl -sf "$GATEWAY/health" >/dev/null && break; sleep 1; done
note "$(curl -sf "$GATEWAY/health")"
for path in /users /posts /reports /rules; do   # one route per service; 401 also means "it answers"
  for _ in $(seq 1 60); do
    code=$(curl -s -o /dev/null -w '%{http_code}' "$GATEWAY$path")
    [ "$code" = 200 ] || [ "$code" = 401 ] && break; sleep 1
  done
  note "$path -> HTTP $code"
done
payload=$(credentials "$SUPPORT_USER" "$SUPPORT_PASSWORD")
response=$(call POST "$USERS/auth/login" "" "$payload")
SUPPORT_TOKEN=$(body_of "$response" | jq -r .accessToken)

step "1. Seven users register and sign in: one who will be reported, six reporters"
read -r TARGET TARGET_TOKEN <<<"$(register mallory "Mallory Price")"
note "mallory-$RUN  Mallory Price  $TARGET"
# The six reporters; index 0 is unused so that NAMES[i] is reporter i.
NAMES=("" alice bob carol dave erin frank)
FULL_NAMES=("" "Alice Moreau" "Bob Fischer" "Carol Nguyen" "Dave Okafor" "Erin Walsh" "Frank Rossi")
declare -a IDS TOKENS
for i in 1 2 3 4 5 6; do
  read -r id token <<<"$(register "${NAMES[i]}" "${FULL_NAMES[i]}")"; IDS[i]=$id; TOKENS[i]=$token
  note "${NAMES[i]}-$RUN  ${FULL_NAMES[i]}  $id"
done

step "2. mallory posts twice: one advertisement, one harmless opinion"
payload=$(post_body "Limited offer" "Buy now!!! Free money, click here: example.test/win")
response=$(call POST "$POSTS/posts" "$TARGET_TOKEN" "$payload"); SPAM=$(body_of "$response" | jq -r .id)
payload=$(post_body "Tempo" "I think the second movement is played too fast in this recording.")
response=$(call POST "$POSTS/posts" "$TARGET_TOKEN" "$payload"); OPINION=$(body_of "$response" | jq -r .id)
note "advertisement  $SPAM"
note "opinion        $OPINION"
note "the forum rules:"; curl -s "$MODERATION/rules" | jq -r '.[] | "     \(.code): \(.title)"'

step "3. R2: a report names a post by the reported user and gives a reason"
response=$(report "${TOKENS[1]}" "$TARGET" "$SPAM" "Advertising")
note "${NAMES[1]} reports the advertisement -> HTTP $(status_of "$response"), $(body_of "$response" | jq -r .status)"
FIRST=$(body_of "$response" | jq -r .id)
show_report "$(decided "${TOKENS[1]}" "$FIRST")"
note "the verdict: $(body_of "$(call GET "$MODERATION/assessments/$FIRST" "$SUPPORT_TOKEN")" | jq -c '{isViolation, ruleCode, assessor, rationale}')"
response=$(report "${TOKENS[1]}" "$TARGET" "$SPAM" "")
note "a report without a reason -> HTTP $(status_of "$response") $(body_of "$response" | jq -r .code)"
note "accepted reports on mallory: $(count_of "$TARGET")"

step "4. R1: the same user reports mallory again, about another post"
response=$(report "${TOKENS[1]}" "$TARGET" "$OPINION" "And this one")
note "${NAMES[1]} reports the opinion -> HTTP $(status_of "$response") $(body_of "$response" | jq -r .code)"
note "accepted reports on mallory: $(count_of "$TARGET")   (unchanged)"

step "5. R4: a report on a post that breaks no rule is rejected and doesn't count"
response=$(report "${TOKENS[6]}" "$TARGET" "$OPINION" "I don't like this user")
REJECTED=$(body_of "$response" | jq -r .id)
note "${NAMES[6]} reports the opinion -> HTTP $(status_of "$response")"
show_report "$(decided "${TOKENS[6]}" "$REJECTED")"
note "the verdict: $(body_of "$(call GET "$MODERATION/assessments/$REJECTED" "$SUPPORT_TOKEN")" | jq -c '{isViolation, ruleCode, assessor, rationale}')"
note "accepted reports on mallory: $(count_of "$TARGET")   (unchanged)"

step "6. R3: three more users report the advertisement: four accepted reports, no block"
for i in 2 3 4; do
  id=$(body_of "$(report "${TOKENS[i]}" "$TARGET" "$SPAM" "Spam")" | jq -r .id)
  show_report "$(decided "${TOKENS[i]}" "$id")"
done
note "accepted reports on mallory: $(count_of "$TARGET")"
note "mallory's account: $(body_of "$(call GET "$USERS/users/$TARGET" "$SUPPORT_TOKEN")" | jq -r .status)"

step "7. R3: the fifth different user reports: the account is blocked"
FIFTH=$(body_of "$(report "${TOKENS[5]}" "$TARGET" "$SPAM" "Spam again")" | jq -r .id)
decided "${TOKENS[5]}" "$FIFTH" >/dev/null
for _ in $(seq 1 50); do
  account=$(body_of "$(call GET "$USERS/users/$TARGET" "$SUPPORT_TOKEN")")
  [ "$(jq -r .status <<<"$account")" = Blocked ] && break; sleep 0.2
done
sleep 1
show_report "$(body_of "$(call GET "$REPORTS/reports/$FIFTH" "$SUPPORT_TOKEN")")"
note "mallory's account: $(jq -c '{status, blockedReason, blockedAt}' <<<"$account")"
note "reports-service:   $(body_of "$(call GET "$REPORTS/reported-users/$TARGET" "$SUPPORT_TOKEN")" | jq -c '{acceptedReports, threshold, blockedAt}')"

step "8. What blocked means"
payload=$(credentials "mallory-$RUN" "$PASSWORD")
response=$(call POST "$USERS/auth/login" "" "$payload")
note "mallory signs in                 -> HTTP $(status_of "$response") $(body_of "$response" | jq -r .code)"
payload=$(post_body "Hello" "Still here")
response=$(call POST "$POSTS/posts" "$TARGET_TOKEN" "$payload")
note "mallory posts with the old token -> HTTP $(status_of "$response") $(body_of "$response" | jq -r .code)"
note "mallory's posts in the list      -> $(curl -s "$POSTS/posts?authorId=$TARGET" | jq length)"
response=$(report "${TOKENS[6]}" "$TARGET" "$SPAM" "Me too")
note "a sixth user reports mallory     -> HTTP $(status_of "$response") $(body_of "$response" | jq -r .code)"

step "9. Support lifts the block: the reports are resolved and the count starts again"
response=$(call POST "$USERS/users/$TARGET/unblock" "$SUPPORT_TOKEN")
note "unblock -> HTTP $(status_of "$response"), account $(body_of "$response" | jq -r .status)"
sleep 1.5
note "reports-service: $(body_of "$(call GET "$REPORTS/reported-users/$TARGET" "$SUPPORT_TOKEN")" | jq -c '{acceptedReports, blockedAt}')"
note "reports on mallory by status: $(body_of "$(call GET "$REPORTS/reports?reportedUserId=$TARGET" "$SUPPORT_TOKEN")" | jq -c 'group_by(.status) | map({(.[0].status): length}) | add')"
note "mallory's posts in the list: $(curl -s "$POSTS/posts?authorId=$TARGET" | jq length)"

bold "Done. RabbitMQ management UI: http://localhost:15672 (guest / guest)"
