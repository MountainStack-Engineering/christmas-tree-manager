terraform {
  required_version = "= 1.14.6"

  backend "local" {}

  required_providers {
    contabo = {
      source  = "contabo/contabo"
      version = "0.1.44"
    }
  }
}

provider "contabo" {}

locals {
  admin_user = "admin"
  # Keep the existing provider names and separate states. app02 is now the isolated gh05 runner.
  products = {
    "ctb-ctm-prod-app01" = "V154"
    "ctb-ctm-prod-app02" = "V153"
  }
}

resource "contabo_secret" "admin" {
  name  = var.name
  type  = "ssh"
  value = trimspace(var.ssh_public_key)
}

# image_id, user_data and default_user apply at creation only. The provider
# reinstalls the server, destroying all data, when one of them changes, and
# opening SSH runs in this same root.
resource "contabo_instance" "server" {
  display_name = var.name
  product_id   = local.products[var.name]
  region       = "EU"
  period       = 1
  image_id     = var.image_id
  default_user = local.admin_user
  ssh_keys     = [tonumber(contabo_secret.admin.id)]

  user_data = templatefile("${path.module}/cloud-init.yaml.tftpl", {
    hostname         = var.name == "ctb-ctm-prod-app02" ? "gh05" : var.name
    admin_user       = local.admin_user
    ssh_public_key   = trimspace(var.ssh_public_key)
    host_key_private = trimspace(var.ssh_host_key_private)
    host_key_public  = trimspace(var.ssh_host_key_public)
  })

  lifecycle {
    prevent_destroy = true
    # cloud-init installs the login key. A difference in the keys the API
    # reports must never reinstall a server that holds data.
    # cancel_date: the contract ends on 18 February 2027. The API reports that
    # date, the provider never sends it, and it is never managed here.
    ignore_changes = [ssh_keys, cancel_date, user_data, image_id, default_user]
  }
}

# The rule list keeps its length and order: provider 0.1.44 mishandles a drop
# rule that moves to another position. Opening SSH only changes the first rule.
resource "contabo_firewall" "server" {
  name         = var.name
  status       = "active"
  instance_ids = [tonumber(contabo_instance.server.id)]

  rules {
    inbound {
      action     = "accept"
      protocol   = "tcp"
      status     = length(var.admin_sources) > 0 ? "active" : "inactive"
      dest_ports = ["22"]
      src_cidr {
        # The inactive rule carries a documentation address, never "everyone".
        ipv4 = length(var.admin_sources) > 0 ? var.admin_sources : ["192.0.2.1/32"]
        ipv6 = []
      }
    }

    inbound {
      action     = "drop"
      protocol   = "any"
      status     = "active"
      dest_ports = []
    }
  }

  lifecycle {
    # The API reports the drop rule with empty address lists, which provider 0.1.44
    # cannot take as configuration (it crashes on create). The rule never changes.
    ignore_changes = [
      rules[0].inbound[1].protocol,
      rules[0].inbound[1].src_cidr,
    ]
  }
}

output "ipv4" {
  value     = try(contabo_instance.server.ip_config[0].v4[0].ip, null)
  sensitive = true
}
