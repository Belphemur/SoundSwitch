import { defineUserConfig } from "vuepress";
import { viteBundler } from "@vuepress/bundler-vite";
import { llmsPlugin } from "@vuepress/plugin-llms";
import { hopeTheme } from "vuepress-theme-hope";

const SITE_HOSTNAME = "https://soundswitch.aaflalo.me";
const SITE_DESCRIPTION =
  "SoundSwitch is a free, open-source Windows app that lets you switch audio playback and recording devices instantly with global hotkeys, per-app rules, profiles and notifications.";
const SITE_AUTHOR = "Antoine Aflalo";

export default defineUserConfig({
  base: "/",
  lang: "en-US",
  title: "SoundSwitch",
  description: SITE_DESCRIPTION,
  head: [
    [
      "script",
      {
        async: true,
        // Loads AdSense Auto Ads (the `?client=` query parameter enables
        // page-level ads). Manual ad units (see <GoogleAd>) are also
        // delivered through this same script.
        src: "https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js",
        crossorigin: "anonymous",
      },
    ],
    [
      "script",
      {},
      `
      var _mtm = window._mtm = window._mtm || [];
      var _paq = window._paq = window._paq || [];
      (window._mtm || []).push({'mtm.startTime': (new Date().getTime()), 'event': 'mtm.Start'});
      var d=document, g=d.createElement('script'), s=d.getElementsByTagName('script')[0];
      g.type='text/javascript'; g.async=true; g.src='https://unami.newmail.app/js/container_dmLA4CEF.js'; s.parentNode.insertBefore(g,s);
      `,
    ],
  ],
  bundler: viteBundler({ viteOptions: { ssr: { noExternal: true } } }),
  plugins: [
    llmsPlugin({
      domain: SITE_HOSTNAME,
      stripHTML: true,
    }),
  ],
  theme: hopeTheme({
    hostname: SITE_HOSTNAME,
    author: {
      name: SITE_AUTHOR,
      url: "https://github.com/Belphemur",
    },
    logo: "/logo-icon.svg",
    favicon: "/favicon.ico",
    repo: "Belphemur/SoundSwitch",
    repoLabel: "GitHub",
    repoDisplay: true,
    metaLocales: {
      author: "Author",
      date: "Published",
      category: "Category",
      tag: "Tag",
      readingTime: "Reading Time",
      pageview: "Page Views",
    },
    navbar: [
      { text: "Home", link: "/" },
      { text: "Getting Started", link: "/getting-started.md" },
      {
        text: "Configuration",
        children: [
          { text: "General", link: "/configuration/general/" },
          { text: "Playback", link: "/configuration/playback.md" },
          { text: "Recording", link: "/configuration/recording.md" },
          { text: "Notifications", link: "/configuration/notifications.md" },
        ],
      },
      {
        text: "Usage",
        children: [
          { text: "Hotkeys", link: "/usage/hotkeys.md" },
          { text: "Profiles", link: "/usage/profiles.md" },
          { text: "App Rules", link: "/usage/app-rules/" },
          { text: "Communications", link: "/usage/communications.md" },
          { text: "CLI", link: "/usage/cli.md" },
        ],
      },
      {
        text: "FAQ",
        link: "/faq/",
      },
      {
        text: "Legal",
        children: [
          { text: "Privacy & Telemetry", link: "/legal/telemetry.md" },
          { text: "Terms and Conditions", link: "/legal/terms.md" },
        ],
      },
      {
        text: "Advanced",
        children: [
          { text: "Auto Updater", link: "/advanced/auto-updater.md" },
          { text: "Multi Language", link: "/advanced/multi-language.md" },
          { text: "Nightly", link: "/advanced/nightly.md" },
          { text: "Troubleshooting", link: "/advanced/troubleshooting.md" },
          { text: "Changelog", link: "/changelog.md" },
        ],
      },
    ],
    sidebar: {
      "/configuration/": [
        {
          text: "Configuration",
          children: [
            { text: "Overview", link: "/configuration/README.md" },
            {
              text: "General",
              collapsible: true,
              children: [
                { text: "Overview", link: "/configuration/general/" },
                { text: "Behavior and audio", link: "/configuration/general/behavior.md" },
                { text: "Update settings", link: "/configuration/general/updates.md" },
                { text: "Language and theme", link: "/configuration/general/language-theme.md" },
              ],
            },
            { text: "Playback", link: "/configuration/playback.md" },
            { text: "Recording", link: "/configuration/recording.md" },
            { text: "Notifications", link: "/configuration/notifications.md" },
          ],
        },
      ],
      "/usage/": [
        {
          text: "Usage",
          children: [
            { text: "Overview", link: "/usage/README.md" },
            { text: "Hotkeys", link: "/usage/hotkeys.md" },
            { text: "Profiles", link: "/usage/profiles.md" },
            {
              text: "App Rules",
              collapsible: true,
              children: [
                { text: "Overview", link: "/usage/app-rules/" },
                { text: "Automatic mode", link: "/usage/app-rules/automatic.md" },
                { text: "Hotkey mode", link: "/usage/app-rules/hotkey.md" },
                { text: "Device pairs", link: "/usage/app-rules/device-pairs.md" },
                { text: "Examples", link: "/usage/app-rules/examples.md" },
                { text: "Troubleshooting", link: "/usage/app-rules/troubleshooting.md" },
              ],
            },
            { text: "Communications", link: "/usage/communications.md" },
            { text: "CLI", link: "/usage/cli.md" },
          ],
        },
      ],
      "/advanced/": [
        {
          text: "Advanced",
          children: [
            { text: "Overview", link: "/advanced/README.md" },
            { text: "Auto Updater", link: "/advanced/auto-updater.md" },
            { text: "Multi Language", link: "/advanced/multi-language.md" },
            { text: "Nightly", link: "/advanced/nightly.md" },
            { text: "Troubleshooting", link: "/advanced/troubleshooting.md" },
            { text: "Changelog", link: "/changelog.md" },
          ],
        },
      ],
      "/faq/": [
        {
          text: "FAQ",
          children: [
            { text: "Overview", link: "/faq/README.md" },
            { text: "Find SoundSwitch", link: "/faq/finding-soundswitch.md" },
            { text: "Quick Menu", link: "/faq/quick-menu.md" },
            { text: "Tray icon wrong after sleep", link: "/faq/tray-icon-wrong-after-sleep.md" },
            { text: "Rename a device", link: "/faq/rename-device.md" },
            { text: "Switch profiles", link: "/faq/switching-profiles.md" },
            { text: "Manually check for update", link: "/faq/manually-check-update.md" },
            { text: "Postpone an update", link: "/faq/postpone-update.md" },
            { text: "Invalid digital signature", link: "/faq/invalid-signature.md" },
            { text: ".NET required after 7.0.0 update", link: "/faq/update-7-0-dotnet-required.md" },
            { text: "App not switching after update", link: "/faq/app-not-switching-after-update.md" },
            { text: "Settings open at startup", link: "/faq/settings-open-at-startup.md" },
            { text: "Command line", link: "/faq/command-line.md" },
          ],
        },
      ],
      "/legal/": [
        {
          text: "Legal",
          children: [
            { text: "Privacy & Telemetry", link: "/legal/telemetry.md" },
            { text: "Terms and Conditions", link: "/legal/terms.md" },
          ],
        },
      ],
      "/": [
        {
          text: "Introduction",
          children: [{ text: "Getting Started", link: "/getting-started.md" }],
        },
      ],
    },
    editLink: false,
    lastUpdated: true,
    contributors: false,
    footer:
      'Released under the <a href="https://github.com/Belphemur/SoundSwitch/blob/master/LICENSE.txt" target="_blank" rel="noopener noreferrer">GNU GPL v3 License</a>. ' +
      'Copyright © 2014–present <a href="https://github.com/Belphemur" target="_blank" rel="noopener noreferrer">Antoine Aflalo</a> &amp; <a href="/contributors.html">contributors</a>.',
    displayFooter: true,
    plugins: {
      icon: {
        assets: "fontawesome-with-brands",
      },
      slimsearch: {
        // Index page metadata so titles, headings and content are searchable.
        indexContent: true,
        // Boost matches in the title over body content.
        searchDelay: 150,
        suggestDelay: 50,
        // Exclude the changelog page from search: its full release notes flood
        // every query with noise.
        filter: (page) => page.path !== "/changelog.html",
      },
      // Open Graph / Twitter / JSON-LD metadata. The plugin reads `hostname`
      // and `author` from the theme options above, plus per-page frontmatter.
      seo: {
        fallBackImage: `${SITE_HOSTNAME}/logo-icon.svg`,
        ogp: (ogp) => ({
          ...ogp,
          "og:site_name": "SoundSwitch",
          "twitter:card": "summary_large_image",
        }),
      },
      // Generates `/sitemap.xml` automatically from the page list.
      sitemap: {
        changefreq: "weekly",
      },
    },
  }),
});
