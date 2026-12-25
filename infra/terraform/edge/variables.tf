variable "account_id" {
  type        = string
  description = "Cloudflare account that owns Access and the CTM Tunnel."
  sensitive   = true
}

variable "zone_id" {
  type        = string
  description = "Cloudflare zone ID for mountainstack.dev."
  sensitive   = true
}

variable "onetimepin_id" {
  type        = string
  description = "ID of the verified one-time PIN identity provider in the same account."
  sensitive   = true
}

variable "team_name" {
  type        = string
  description = "Zero Trust team name, the first label of the account's cloudflareaccess.com domain."
  sensitive   = true

  validation {
    condition     = can(regex("^[a-z0-9]([a-z0-9-]*[a-z0-9])?$", var.team_name))
    error_message = "Supply the team name only, without a domain."
  }
}

variable "allow_emails" {
  type        = set(string)
  description = "Exact email addresses supplied from protected input."
  sensitive   = true

  validation {
    condition     = length(var.allow_emails) > 0
    error_message = "Supply at least one address. To close CTM, use `ctm close` or `terraform destroy`."
  }

  validation {
    condition = alltrue([
      for address in var.allow_emails :
      can(regex("^[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+([.][A-Za-z0-9-]+)+$", address))
    ])
    error_message = "Supply only exact email addresses."
  }
}

variable "microsoft_login_verified" {
  description = "Remove the CTM Access prompt only after a real Entra login and the rejection of password logins have been verified."
  type        = bool
  nullable    = false
  default     = false
}
