"""Browser part of stack.py. Reads its task as JSON on standard input."""
import json
import sys

from playwright.sync_api import expect, sync_playwright

HOST = "ctm.mountainstack.dev"
stage = "launch"


def sign_in(page, base, task):
    global stage
    stage = "open the interactive login"
    with page.expect_websocket() as connection:
        page.goto(base + "/login")
    assert "/_blazor" in connection.value.url
    page.wait_for_function("document.activeElement?.id === 'f-userName'")
    stage = "sign in"
    page.locator("#f-userName").fill(task["account"])
    page.locator("#f-password").fill(task["password"])
    page.get_by_role("button", name="Anmelden").click()
    page.wait_for_url(base + "/")


def enter_pickup(page, base, task):
    global stage
    stage = "enter a pickup"
    page.goto(base + "/registration/add")
    expect(page.get_by_role("heading", name="Abholung erfassen")).to_be_visible()
    save = page.get_by_role("button", name="Speichern", exact=True)
    expect(save).to_be_enabled()
    page.locator("#f-RegistrationPointId").select_option("point")
    page.locator("#f-Customer").fill(task["marker"])
    page.locator("#f-StreetId").select_option("street")
    page.locator("#f-Housenumber").fill("10")
    page.locator("#f-TreeCount").fill("1")
    save.click()
    expect(page.get_by_text("Abholung gespeichert", exact=False).first).to_be_visible()


def export(page, base, task):
    global stage
    stage = "export with the session"
    page.goto(base + "/")
    assert page.url == base + "/"
    assert page.evaluate("""async marker => {
        const response = await fetch('/export/registrations/csv');
        return response.ok && (await response.text()).includes(marker);
    }""", task["marker"])


def main():
    task = json.load(sys.stdin)
    base = f"https://{HOST}:9443"
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch(args=[f"--host-resolver-rules=MAP {HOST} {task['address']}",
                                                   "--no-proxy-server"])
        context = browser.new_context(ignore_https_errors=True)
        page = context.new_page()
        page.set_default_timeout(20000)
        if task.get("cookies"):
            context.add_cookies(task["cookies"])
        else:
            sign_in(page, base, task)
            enter_pickup(page, base, task)
        export(page, base, task)
        print(json.dumps(context.cookies()))


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(f"Browser check failed at {stage} ({type(error).__name__})", file=sys.stderr)
        sys.exit(1)
