import asyncio
import json
from playwright.async_api import async_playwright

async def main():
    async with async_playwright() as p:
        browser = await p.chromium.launch(headless=True)
        context = await browser.new_context(user_agent="Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36")
        page = await context.new_page()

        print("Navigating to forum login...")
        await page.goto("https://forum.majestic-rp.ru/login/", wait_until="networkidle", timeout=60000)
        await page.wait_for_timeout(5000)

        # Check if login form exists
        try:
            await page.fill('input[name="login"]', "Golub4ik")
            await page.fill('input[name="password"]', "golub2389")
            await page.click('button:has-text("Войти"), input[value="Войти"], button[type="submit"]')
            print("Logged in, waiting...")
            await page.wait_for_timeout(5000)
        except Exception as e:
            print(f"Login form note: {e}")

        urls = [
            ("advocate", "https://forum.majestic-rp.ru/threads/zakon-ob-advokat-skoi-deyatel-nosti-i-advokature-v-shtate-san-andreas.3505204/"),
            ("prosecutor", "https://forum.majestic-rp.ru/threads/zakon-o-deyatel-nosti-ofisa-general-nogo-prokurora-shtata-san-andreas.3505213/")
        ]

        results = {}
        for name, url in urls:
            print(f"Fetching {name} from {url}...")
            await page.goto(url, wait_until="networkidle", timeout=60000)
            await page.wait_for_timeout(6000)
            
            # Extract post content
            posts = await page.eval_on_selector_all(".message-body .bbWrapper", "elements => elements.map(e => e.innerText)")
            if not posts:
                posts = [await page.inner_text("body")]
            results[name] = "\n\n--- POST ---\n\n".join(posts)
            print(f"Fetched {name}: {len(results[name])} chars")

        with open("C:/Golub4ikHelper/data/roles_laws.json", "w", encoding="utf-8") as f:
            json.dump(results, f, ensure_ascii=False, indent=2)

        with open("C:/Golub4ikHelper/data/advocate_law.txt", "w", encoding="utf-8") as f:
            f.write(results.get("advocate", ""))

        with open("C:/Golub4ikHelper/data/prosecutor_law.txt", "w", encoding="utf-8") as f:
            f.write(results.get("prosecutor", ""))

        print("Saved laws successfully!")
        await browser.close()

if __name__ == "__main__":
    asyncio.run(main())
