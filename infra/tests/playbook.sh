#!/bin/sh
# Run the playbook twice on a fresh Ubuntu; the second run must change nothing.
# Services are skipped because a container has no systemd.
#   docker run --rm --cap-add NET_ADMIN -v "$PWD/infra:/infra:ro" ubuntu:24.04 sh /infra/tests/playbook.sh
set -eu
export DEBIAN_FRONTEND=noninteractive LANG=C.UTF-8
apt-get update -qq >/dev/null
apt-get install -y -qq ansible-core git python3-apt >/dev/null
ansible-playbook -i localhost, --syntax-check /infra/ansible/site.yml
play() { ansible-playbook -i localhost, -c local -e ctm_services=false /infra/ansible/site.yml; }
play
second=$(play)
echo "$second"
echo "$second" | grep -Eq 'localhost .* changed=0 .* failed=0 '
