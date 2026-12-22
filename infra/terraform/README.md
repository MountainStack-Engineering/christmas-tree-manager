# Terraform

Two independent roots, each with a local state file that stays outside the repository:

- `server/`: the Contabo server, its first installation and the provider firewall.
- `edge/`: Cloudflare tunnel, Access and DNS.

Use Terraform 1.14.6. State and plan files contain secrets: keep them in a private,
backed-up place and never commit them.

## server

Credentials come from `CNTB_OAUTH2_CLIENT_ID`, `CNTB_OAUTH2_CLIENT_SECRET`,
`CNTB_OAUTH2_USER` and `CNTB_OAUTH2_PASS`. Inputs come from `TF_VAR_…`:

| Variable | Content |
| --- | --- |
| `image_id` | Contabo image UUID of Ubuntu 24.04 |
| `ssh_public_key` | ed25519 key that may log in as `admin` |
| `ssh_host_key_private`, `ssh_host_key_public` | host key generated beforehand (`ssh-keygen -t ed25519 -N ''`) |
| `admin_sources` | IPv4 `/32` addresses allowed to reach SSH, default none |

First installation of the existing server. **The apply erases it.** The server and its
provider firewall, which drops everything, both exist already and are imported, so that
the server is never without one. Only the SSH key secret is created. The contract is
cancelled and ends on 18 February 2027.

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
(`terraform state rm contabo_instance.server`), import it again and repeat.

Open SSH only while somebody works on the server, and close it afterwards:

```sh
terraform apply -var 'admin_sources=["<your address>/32"]'
terraform apply
```

Read every plan. A change of `contabo_instance.server`:

| Attribute | Effect |
| --- | --- |
| `image_id`, `user_data`, `default_user`, `root_password` | **reinstall, all data lost** |
| `ssh_keys` | reinstall in the provider; ignored by this configuration |
| `display_name` | rename only |
| `product_id`, `region`, `period`, `license` | nothing happens at Contabo |

`user_data` changes with every input above except `admin_sources` and with every
edit of `cloud-init.yaml.tftpl`. On a server with data, do not apply such a plan.
No attribute replaces the instance, and `prevent_destroy` refuses a destroy, which
would cancel the contract.

## edge

The API token comes from `CLOUDFLARE_API_TOKEN`. Inputs come from `TF_VAR_…`:

| Variable | Content |
| --- | --- |
| `account_id`, `zone_id` | Cloudflare account and the zone of `mountainstack.dev` |
| `onetimepin_id` | ID of the one-time code login method in that account |
| `team_name` | Zero Trust team name |
| `allow_emails` | set of exact e-mail addresses; empty: nobody gets in |
| `publish_dns` | `true` creates the DNS record, default `false` |

```sh
terraform init -backend-config=path=/private/ctm-edge.tfstate
terraform apply
terraform output -raw tunnel_token   # goes to /etc/ctm/tunnel/token on the server
```

The tunnel ends at `http://proxy:8081` on the server. Access protects the whole host
name, and `cloudflared` verifies the Access token of this application itself.

## Tests

In each root:

```sh
terraform init -backend=false
terraform validate
terraform test
```
