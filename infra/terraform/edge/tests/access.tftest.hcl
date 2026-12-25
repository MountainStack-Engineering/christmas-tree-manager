mock_provider "cloudflare" {
  mock_resource "cloudflare_zero_trust_access_application" {
    defaults = { aud = "invented-audience" }
  }
}

variables {
  account_id    = "00000000000000000000000000000000"
  zone_id       = "00000000000000000000000000000000"
  onetimepin_id = "00000000-0000-0000-0000-000000000000"
  team_name     = "invented-team"
  allow_emails  = ["fixture@example.invalid"]
}

run "dns_access_and_route" {
  command = plan
  assert {
    condition = (
      cloudflare_dns_record.ctm.name == "ctm.mountainstack.dev" &&
      cloudflare_zero_trust_access_application.ctm[0].session_duration == "24h" &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[0].service == "http://proxy:8081" &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[1].service == "http_status:404"
    )
    error_message = "The name must lead through Access to the proxy, with sessions of a day."
  }
}

run "reject_empty_list" {
  command = plan
  variables {
    allow_emails = []
  }
  expect_failures = [var.allow_emails]
}

run "reject_domain_allow" {
  command = plan
  variables {
    allow_emails = ["example.invalid"]
  }
  expect_failures = [var.allow_emails]
}

run "exact_address_only" {
  command = plan
  variables {
    allow_emails = [join("@", ["fixture", "example.invalid"])]
  }
  assert {
    condition = (
      cloudflare_zero_trust_access_policy.allow[0].decision == "allow" &&
      length(cloudflare_zero_trust_access_policy.allow[0].include) == 1 &&
      one(cloudflare_zero_trust_access_policy.allow[0].include).email.email == join("@", ["fixture", "example.invalid"]) &&
      length(cloudflare_zero_trust_access_application.ctm[0].policies) == 1 &&
      length(cloudflare_zero_trust_access_application.ctm[0].allowed_idps) == 1
    )
    error_message = "A single approved address requires one exact allow rule and one login method."
  }
}

run "tunnel_checks_the_access_token" {
  command = apply
  assert {
    condition = (
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[0].origin_request.access.required &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[0].origin_request.access.team_name == "invented-team" &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[0].origin_request.access.aud_tag == tolist(["invented-audience"]) &&
      cloudflare_zero_trust_access_application.ctm[0].domain == "ctm.mountainstack.dev"
    )
    error_message = "cloudflared must require the token of the CTM application."
  }
}

run "microsoft_only_keeps_the_tunnel" {
  command = plan
  variables {
    microsoft_login_verified = true
  }
  assert {
    condition = (
      length(cloudflare_zero_trust_access_application.ctm) == 0 &&
      length(cloudflare_zero_trust_access_policy.allow) == 0 &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[0].origin_request.access == null &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[0].service == "http://proxy:8081" &&
      cloudflare_dns_record.ctm.proxied && cloudflare_dns_record.ctm.name == "ctm.mountainstack.dev"
    )
    error_message = "Microsoft login replaces only the CTM Access application and token check."
  }
}
