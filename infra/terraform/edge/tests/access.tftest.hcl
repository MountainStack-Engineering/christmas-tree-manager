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
}

run "closed_without_input" {
  command = plan
  assert {
    condition = (
      length(cloudflare_zero_trust_access_policy.allow) == 0 &&
      cloudflare_zero_trust_access_policy.closed[0].decision == "deny" &&
      length(cloudflare_dns_record.ctm) == 0
    )
    error_message = "An empty allowlist must not create an allow policy or publish DNS by default."
  }
}

run "published_but_closed" {
  command = plan
  variables {
    publish_dns = true
  }
  assert {
    condition = (
      length(cloudflare_dns_record.ctm) == 1 &&
      length(cloudflare_zero_trust_access_policy.closed) == 1 &&
      length(cloudflare_zero_trust_access_policy.allow) == 0 &&
      length(cloudflare_zero_trust_access_application.ctm.policies) == 1 &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[0].service == "http://proxy:8081" &&
      cloudflare_zero_trust_tunnel_cloudflared_config.ctm.config.ingress[1].service == "http_status:404"
    )
    error_message = "Published DNS still requires Access and the route must end at the proxy."
  }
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
      length(cloudflare_zero_trust_access_policy.closed) == 0 &&
      cloudflare_zero_trust_access_policy.allow[0].decision == "allow" &&
      length(cloudflare_zero_trust_access_policy.allow[0].include) == 1 &&
      one(cloudflare_zero_trust_access_policy.allow[0].include).email.email == join("@", ["fixture", "example.invalid"]) &&
      length(cloudflare_zero_trust_access_application.ctm.policies) == 1 &&
      length(cloudflare_zero_trust_access_application.ctm.allowed_idps) == 1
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
      cloudflare_zero_trust_access_application.ctm.domain == "ctm.mountainstack.dev"
    )
    error_message = "cloudflared must require the token of the CTM application."
  }
}
