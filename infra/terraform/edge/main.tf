terraform {
  required_version = "= 1.14.6"

  backend "local" {}

  required_providers {
    cloudflare = {
      source  = "cloudflare/cloudflare"
      version = "5.23.0"
    }
  }
}

provider "cloudflare" {}

locals {
  hostname = "ctm.mountainstack.dev"
}

resource "cloudflare_zero_trust_access_application" "ctm" {
  account_id                = var.account_id
  name                      = "CTM season"
  domain                    = local.hostname
  type                      = "self_hosted"
  session_duration          = "8h"
  allowed_idps              = [var.onetimepin_id]
  auto_redirect_to_identity = true
  policies = concat(
    [for policy in cloudflare_zero_trust_access_policy.allow : { id = policy.id, precedence = 1 }],
    [for policy in cloudflare_zero_trust_access_policy.closed : { id = policy.id, precedence = 1 }],
  )
}

resource "cloudflare_zero_trust_access_policy" "allow" {
  count      = length(var.allow_emails) == 0 ? 0 : 1
  account_id = var.account_id
  name       = "Approved CTM operators"
  decision   = "allow"
  include    = [for address in sort(tolist(var.allow_emails)) : { email = { email = address } }]
}

resource "cloudflare_zero_trust_access_policy" "closed" {
  count      = length(var.allow_emails) == 0 ? 1 : 0
  account_id = var.account_id
  name       = "CTM closed"
  decision   = "deny"
  include    = [{ everyone = {} }]
}

resource "cloudflare_zero_trust_tunnel_cloudflared" "ctm" {
  account_id = var.account_id
  name       = "ctm-season"
  config_src = "cloudflare"
}

resource "cloudflare_zero_trust_tunnel_cloudflared_config" "ctm" {
  account_id = var.account_id
  tunnel_id  = cloudflare_zero_trust_tunnel_cloudflared.ctm.id
  config = {
    ingress = [
      {
        hostname = local.hostname
        service  = "http://proxy:8081"
        origin_request = {
          http_host_header = local.hostname
          # cloudflared checks the Access token itself, so a mistake in Access
          # alone does not open the app.
          access = {
            required  = true
            team_name = var.team_name
            aud_tag   = [cloudflare_zero_trust_access_application.ctm.aud]
          }
        }
      },
      { service = "http_status:404" },
    ]
  }
}

resource "cloudflare_dns_record" "ctm" {
  count   = var.publish_dns ? 1 : 0
  zone_id = var.zone_id
  name    = local.hostname
  type    = "CNAME"
  content = "${cloudflare_zero_trust_tunnel_cloudflared.ctm.id}.cfargotunnel.com"
  proxied = true
  ttl     = 1

  depends_on = [
    cloudflare_zero_trust_access_policy.allow,
    cloudflare_zero_trust_access_policy.closed,
    cloudflare_zero_trust_tunnel_cloudflared_config.ctm,
  ]
}

data "cloudflare_zero_trust_tunnel_cloudflared_token" "ctm" {
  account_id = var.account_id
  tunnel_id  = cloudflare_zero_trust_tunnel_cloudflared.ctm.id
}

output "tunnel_id" {
  value = cloudflare_zero_trust_tunnel_cloudflared.ctm.id
}

output "tunnel_token" {
  value     = data.cloudflare_zero_trust_tunnel_cloudflared_token.ctm.token
  sensitive = true
}
