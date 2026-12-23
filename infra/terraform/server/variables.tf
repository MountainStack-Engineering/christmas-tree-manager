variable "name" {
  description = "Which server this state belongs to."
  type        = string
  nullable    = false

  validation {
    condition     = contains(keys(local.products), var.name)
    error_message = "Use ctb-ctm-prod-app01 or ctb-ctm-prod-app02."
  }
}

variable "image_id" {
  description = "Contabo image UUID of Ubuntu 24.04. A change reinstalls the server."
  type        = string
  nullable    = false

  validation {
    condition     = can(regex("^[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}$", var.image_id))
    error_message = "Use a Contabo image UUID."
  }
}

variable "ssh_public_key" {
  description = "Public ed25519 key that may log in as admin."
  type        = string
  nullable    = false

  validation {
    condition     = can(regex("^ssh-ed25519 [A-Za-z0-9+/=]+( [^\"\\n]*)?$", trimspace(var.ssh_public_key)))
    error_message = "Use one ssh-ed25519 public key."
  }
}

variable "ssh_host_key_private" {
  description = "Private ed25519 SSH host key of the server, so that the first connection can be verified."
  type        = string
  nullable    = false
  sensitive   = true

  validation {
    condition     = startswith(trimspace(var.ssh_host_key_private), "-----BEGIN OPENSSH PRIVATE KEY-----")
    error_message = "Use a private key in OpenSSH format."
  }
}

variable "ssh_host_key_public" {
  description = "Public half of the SSH host key."
  type        = string
  nullable    = false

  validation {
    condition     = can(regex("^ssh-ed25519 [A-Za-z0-9+/=]+( [^\"\\n]*)?$", trimspace(var.ssh_host_key_public)))
    error_message = "Use one ssh-ed25519 public key."
  }
}

variable "admin_sources" {
  description = "IPv4 /32 addresses that may reach SSH while somebody works on the server. Empty: closed."
  type        = set(string)
  default     = []
  nullable    = false

  validation {
    condition = alltrue([
      for source in var.admin_sources : try(
        cidrnetmask(source) == "255.255.255.255" &&
        source == "${cidrhost(source, 0)}/32" &&
        source != "0.0.0.0/32",
        false
      )
    ])
    error_message = "Use single IPv4 addresses in the form a.b.c.d/32."
  }
}
