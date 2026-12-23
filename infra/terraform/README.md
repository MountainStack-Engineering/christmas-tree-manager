# Terraform

Two independent roots, each with a local state file that stays outside the repository:

- `server/`: one Contabo server, its first installation and the provider firewall. The
  season server and its spare use this root with one state file each.
- `edge/`: Cloudflare tunnel, Access and DNS.

Use Terraform 1.14.6. State and plan files contain secrets: keep them in a private,
backed-up place and never commit them.

## server

Credentials come from `CNTB_OAUTH2_CLIENT_ID`, `CNTB_OAUTH2_CLIENT_SECRET`,
`CNTB_OAUTH2_USER` and `CNTB_OAUTH2_PASS`. Inputs come from `TF_VAR_…`:

| Variable | Content |
| --- | --- |
| `name` | `ctb-ctm-prod-app01` (season server) or `ctb-ctm-prod-app02` (spare), decides the product |
| `image_id` | Contabo image UUID of Ubuntu 24.04 |
| `ssh_public_key` | ed25519 key that may log in as `admin` |
| `ssh_host_key_private`, `ssh_host_key_public` | host key generated beforehand (`ssh-keygen -t ed25519 -N ''`) |
| `admin_sources` | IPv4 `/32` addresses allowed to reach SSH, default none |

`image_id`, `user_data` and `default_user` apply only when the server is created, so
that changed inputs never reinstall a server with data. To reinstall on purpose, remove
these three names from `ignore_changes` in `server/main.tf` for that one apply.

Each server has its own state file, `/private/ctm-server.tfstate` for the season server
and `/private/ctm-spare.tfstate` for the spare. To change from one to the other, set
`TF_VAR_name` and run `terraform init -reconfigure -backend-config=path=…` with its file.
Never use `-migrate-state`. A plan that renames the server means that name and state
file do not belong together: do not apply it.

### First installation of an existing server

Remove the three names as described above. **The apply erases the server.** The server and its
provider firewall, which drops everything, both exist already and are imported, so that
the server is never without one. Only the SSH key secret is created. The contract is
cancelled and ends on 18 February 2027.

The old provider firewall of the spare has other rules than a single drop rule. For its
first apply, also remove the two entries from `ignore_changes` of the firewall, or the
last rule keeps fields of the rule that stood there and no longer drops everything. The
plan has to show two rules, the last one a drop with `protocol = "any"`, no ports and no
source.

The commands for the season server; for the spare use its name and state file:

```sh
terraform init -backend-config=path=/private/ctm-server.tfstate
terraform import contabo_instance.server <instance id>
terraform import contabo_firewall.server <firewall id>
terraform plan -out=/private/ctm-server.plan   # instance, firewall: update in place; secret: create
terraform apply /private/ctm-server.plan
terraform plan -detailed-exitcode              # must report no changes
```

The provider ignores API errors while it updates an instance. A successful apply is
therefore no proof of a reinstall: verify the host key on the first connection
(`ssh -o StrictHostKeyChecking=yes` with a `known_hosts` line made from the public
host key). If the key does not match, remove the instance from the state
(`terraform state rm contabo_instance.server`), import it again and repeat. The same
steps reinstall a server whose inputs have not changed. Then restore every `ignore_changes`.

Open SSH only while somebody works on the server, and close it afterwards:

```sh
terraform apply -var 'admin_sources=["<your address>/32"]'
terraform apply
```

Read every plan. A change of `contabo_instance.server`:

| Attribute | Effect |
| --- | --- |
| `display_name` | rename only |
| `product_id`, `region`, `period`, `license` | nothing happens at Contabo |
| `root_password` (not set here) | **reinstall, all data lost** |

No attribute replaces the instance, and `prevent_destroy` refuses a destroy, which
would cancel the contract.

## edge

The API token comes from `CLOUDFLARE_API_TOKEN`. Inputs come from `TF_VAR_…`:

| Variable | Content |
| --- | --- |
| `account_id`, `zone_id` | Cloudflare account and the zone of `mountainstack.dev` |
| `onetimepin_id` | ID of the one-time code login method in that account |
| `team_name` | Zero Trust team name |
| `allow_emails` | set of exact e-mail addresses, at least one |

```sh
terraform init -backend-config=path=/private/ctm-edge.tfstate
terraform apply
terraform output -raw tunnel_token   # goes to /etc/ctm/tunnel/token on the server
```

The tunnel ends at `http://proxy:8081` on the server. Access protects the whole host
name, and `cloudflared` verifies the Access token of this application itself. A login
lasts 24 hours. The DNS record is created with the rest. To close CTM for the season, run
`terraform destroy` here or `sudo ctm close` on the server.

## Tests

In each root:

```sh
terraform init -backend=false
terraform validate
terraform test
```
