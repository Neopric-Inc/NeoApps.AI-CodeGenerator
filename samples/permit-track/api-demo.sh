#!/bin/bash
# Calls the PermitTrack API the way another system would (the sequence shown in the video).
# usage: API=http://localhost:5100/v1/api OFFICIAL_PW=... INSPECTOR_PW=... bash samples/permit-track/api-demo.sh
set -e
: "${API:?set API}"
tok() { curl -s -X POST "$API/Token" -H 'Content-Type: application/json' -d "{\"username\":\"$1\",\"password\":\"$2\"}" | python3 -c 'import json,sys;print(json.load(sys.stdin)["document"]["accessToken"])'; }
TOKEN=$(tok bo.official "$OFFICIAL_PW"); INSPECTOR_TOKEN=$(tok dana.inspector "$INSPECTOR_PW")
curl -s "$API/permits?page=1&itemsPerPage=10" -H "Authorization: Bearer $TOKEN"; echo
issue() {  # PUT needs the whole record: read it, change the status, send it back
  curl -s "$API/permits/1" -H "Authorization: Bearer $TOKEN" | python3 -c 'import json,sys;d=json.load(sys.stdin)["document"];[d.pop(k,None) for k in ("createdBy","modifiedBy","createdAt","modifiedAt","created_by_user","modified_by_user")];d["permit_status"]="Issued";print(json.dumps(d))' |
  curl -s -X PUT "$API/permits/1" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' -d @-; echo; }
issue   # refused: needs a passed final inspection
curl -s -X POST "$API/inspections" -H "Authorization: Bearer $INSPECTOR_TOKEN" -H 'Content-Type: application/json' \
  -d '{"permit_id":1,"inspection_type":"Final","inspector":"Dana Cole","inspected_on":"2026-11-29","result":"Passed"}'; echo
issue   # now allowed
curl -s "$API/permit_status_history?page=1&itemsPerPage=10" -H "Authorization: Bearer $TOKEN"; echo
