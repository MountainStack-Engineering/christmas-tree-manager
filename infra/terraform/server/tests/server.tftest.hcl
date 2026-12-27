mock_provider "contabo" {
  mock_resource "contabo_secret" {
    defaults = { id = "1001" }
  }
  mock_resource "contabo_instance" {
    defaults = { id = "2002" }
  }
}

variables {
  name                 = "ctb-ctm-prod-app01"
  image_id             = "00000000-0000-0000-0000-000000000000"
  ssh_public_key       = "ssh-ed25519 AAAAinventedAdminKey test"
  ssh_host_key_private = "-----BEGIN OPENSSH PRIVATE KEY-----\ninvented\n-----END OPENSSH PRIVATE KEY-----\n"
  ssh_host_key_public  = "ssh-ed25519 AAAAinventedHostKey"
}

run "names_and_closed_by_default" {
  command = apply

  assert {
    condition = (
      contabo_instance.server.display_name == "ctb-ctm-prod-app01" &&
      contabo_secret.admin.name == "ctb-ctm-prod-app01" &&
      contabo_firewall.server.name == "ctb-ctm-prod-app01" &&
      contabo_instance.server.product_id == "V154" &&
      contabo_instance.server.default_user == "admin"
    )
    error_message = "The server, key and firewall must carry the server name."
  }

  assert {
    condition = (
      contabo_firewall.server.status == "active" &&
      contabo_firewall.server.rules[0].inbound[0].status == "inactive" &&
      contabo_firewall.server.rules[0].inbound[0].src_cidr[0].ipv4 == toset(["192.0.2.1/32"]) &&
      contabo_firewall.server.rules[0].inbound[1].action == "drop" &&
      length(contabo_firewall.server.rules[0].inbound) == 2
    )
    error_message = "Without sources nothing may reach the server."
  }

  assert {
    condition = alltrue([
      startswith(contabo_instance.server.user_data, "#cloud-config\n"),
      yamldecode(contabo_instance.server.user_data).ssh_keys.ed25519_public == "ssh-ed25519 AAAAinventedHostKey",
      yamldecode(contabo_instance.server.user_data).ssh_keys.ed25519_private == var.ssh_host_key_private,
      yamldecode(contabo_instance.server.user_data).users[0].name == "admin",
      yamldecode(contabo_instance.server.user_data).packages == ["ansible-core", "git"],
    ])
    error_message = "cloud-init must carry the given host key, the admin user and only the two packages."
  }
}

run "runner_server" {
  command   = plan
  state_key = "isolated_runner"

  variables {
    name = "ctb-ctm-prod-app02"
  }

  # Fresh installation, separate from the CTM state and its lifecycle protection.
  assert {
    condition = (
      contabo_instance.server.display_name == "ctb-ctm-prod-app02" &&
      yamldecode(contabo_instance.server.user_data).hostname == "gh05" &&
      contabo_instance.server.product_id == "V153" &&
      contabo_secret.admin.name == "ctb-ctm-prod-app02" &&
      contabo_firewall.server.name == "ctb-ctm-prod-app02"
    )
    error_message = "Keep the provider identity and install only the gh05 guest."
  }
}

run "refuse_unknown_name" {
  command = plan
  variables {
    name = "ctb-ctm-prod-app03"
  }
  expect_failures = [var.name]
}

run "other_inputs_never_reinstall" {
  command = plan

  variables {
    image_id             = "11111111-1111-1111-1111-111111111111"
    ssh_public_key       = "ssh-ed25519 AAAAotherAdminKey"
    ssh_host_key_private = "-----BEGIN OPENSSH PRIVATE KEY-----\nother\n-----END OPENSSH PRIVATE KEY-----\n"
    ssh_host_key_public  = "ssh-ed25519 AAAAotherHostKey"
  }

  assert {
    condition = (
      contabo_instance.server.image_id == "00000000-0000-0000-0000-000000000000" &&
      contabo_instance.server.default_user == "admin" &&
      yamldecode(contabo_instance.server.user_data).ssh_keys.ed25519_public == "ssh-ed25519 AAAAinventedHostKey" &&
      yamldecode(contabo_instance.server.user_data).users[0].ssh_authorized_keys == ["ssh-ed25519 AAAAinventedAdminKey test"]
    )
    error_message = "Changed inputs must not change the installation of an existing server."
  }
}

run "opened_only_for_given_addresses" {
  command = plan

  variables {
    admin_sources = ["198.51.100.7/32"]
  }

  assert {
    condition = (
      contabo_firewall.server.rules[0].inbound[0].status == "active" &&
      contabo_firewall.server.rules[0].inbound[0].dest_ports == toset(["22"]) &&
      contabo_firewall.server.rules[0].inbound[0].src_cidr[0].ipv4 == toset(["198.51.100.7/32"]) &&
      contabo_firewall.server.rules[0].inbound[1].action == "drop"
    )
    error_message = "SSH must open only for the given addresses."
  }
}

run "refuse_network" {
  command = plan
  variables {
    admin_sources = ["198.51.100.0/24"]
  }
  expect_failures = [var.admin_sources]
}

run "refuse_everyone" {
  command = plan
  variables {
    admin_sources = ["0.0.0.0/0"]
  }
  expect_failures = [var.admin_sources]
}

run "refuse_bare_address" {
  command = plan
  variables {
    admin_sources = ["198.51.100.7"]
  }
  expect_failures = [var.admin_sources]
}
