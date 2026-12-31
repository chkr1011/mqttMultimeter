import { defineConfig } from 'vitepress'

const SITE_URL = 'https://chkr1011.github.io/mqttMultimeter'
const DEFAULT_DESCRIPTION = 'Free cross-platform MQTT 5.0 and 3.1.1 client for Windows, Linux, and macOS. Inspect topics, decode JSON/Hex/Sparkplug B payloads, monitor $SYS metrics, and automate with JavaScript.'
const DEFAULT_OG_IMAGE = `${SITE_URL}/screenshots/readme/TopicExplorer.png`

const SOFTWARE_APP_JSON_LD = JSON.stringify({
  '@context': 'https://schema.org',
  '@type': 'SoftwareApplication',
  name: 'mqttMultimeter',
  applicationCategory: 'DeveloperApplication',
  operatingSystem: 'Windows, Linux, macOS',
  softwareHelp: `${SITE_URL}/getting-started`,
  url: `${SITE_URL}/`,
  downloadUrl: 'https://github.com/chkr1011/mqttMultimeter/releases',
  codeRepository: 'https://github.com/chkr1011/mqttMultimeter',
  license: 'https://opensource.org/licenses/MIT',
  description: DEFAULT_DESCRIPTION,
  screenshot: [
    `${SITE_URL}/screenshots/readme/TopicExplorer.png`,
    `${SITE_URL}/screenshots/readme/PayloadCharts.png`,
    `${SITE_URL}/screenshots/readme/PayloadDiff.png`,
    `${SITE_URL}/screenshots/readme/BrokerDashboard.png`,
    `${SITE_URL}/screenshots/readme/TrafficProfiler.png`
  ],
  offers: {
    '@type': 'Offer',
    price: '0',
    priceCurrency: 'USD'
  }
})

export default defineConfig({
  title: 'mqttMultimeter',
  titleTemplate: ':title — mqttMultimeter',
  description: DEFAULT_DESCRIPTION,
  lang: 'en-US',
  base: '/mqttMultimeter/',
  cleanUrls: true,
  lastUpdated: true,
  sitemap: {
    hostname: `${SITE_URL}/`
  },
  srcExclude: [
    'channel-handling.md',
    'high-throughput-guide.md',
    'mosquitto-unsuback-dropped-issue.md'
  ],

  head: [
    ['link', { rel: 'icon', type: 'image/png', href: '/mqttMultimeter/favicon.png' }],
    ['meta', { property: 'og:site_name', content: 'mqttMultimeter' }],
    ['meta', { property: 'og:type', content: 'website' }],
    ['meta', { name: 'twitter:card', content: 'summary_large_image' }]
  ],

  transformPageData(pageData) {
    const cleanPath = pageData.relativePath
      .replace(/(^|\/)index\.md$/, '$1')
      .replace(/\.md$/, '')
    const canonicalUrl = cleanPath ? `${SITE_URL}/${cleanPath}` : `${SITE_URL}/`

    const pageTitle = pageData.frontmatter.title
      ? (pageData.frontmatter.titleTemplate === false
          ? String(pageData.frontmatter.title)
          : `${pageData.frontmatter.title} — mqttMultimeter`)
      : `${pageData.title || 'mqttMultimeter'} — mqttMultimeter`
    const pageDescription = String(pageData.frontmatter.description || pageData.description || DEFAULT_DESCRIPTION)
    const ogImagePath = pageData.frontmatter.ogImage
      ? `${SITE_URL}/${String(pageData.frontmatter.ogImage).replace(/^\//, '')}`
      : DEFAULT_OG_IMAGE

    pageData.frontmatter.head ??= []
    pageData.frontmatter.head.push(
      ['link', { rel: 'canonical', href: canonicalUrl }],
      ['meta', { property: 'og:title', content: pageTitle }],
      ['meta', { property: 'og:description', content: pageDescription }],
      ['meta', { property: 'og:url', content: canonicalUrl }],
      ['meta', { property: 'og:image', content: ogImagePath }],
      ['meta', { name: 'twitter:title', content: pageTitle }],
      ['meta', { name: 'twitter:description', content: pageDescription }],
      ['meta', { name: 'twitter:image', content: ogImagePath }]
    )

    if (pageData.relativePath === 'index.md') {
      pageData.frontmatter.head.push([
        'script',
        { type: 'application/ld+json' },
        SOFTWARE_APP_JSON_LD
      ])
    }
  },

  themeConfig: {
    logo: '/logo.png',
    siteTitle: 'mqttMultimeter',

    nav: [
      { text: 'Getting Started', link: '/getting-started' },
      {
        text: 'Features',
        items: [
          { text: 'Topic Explorer', link: '/features/topic-explorer' },
          { text: 'Live Payload Charts', link: '/features/payload-charts' },
          { text: 'Payload Diff View', link: '/features/payload-diff' },
          { text: 'Payload Previews & Hex', link: '/features/payload-inspection' },
          { text: 'Broker Dashboard & Traffic Profiler', link: '/features/broker-dashboard' },
          { text: 'Inflight Messages', link: '/features/inflight' },
          { text: 'Connections, TLS & Auth', link: '/features/connections-security' },
          { text: 'Publish & Subscribe', link: '/features/publish-subscribe' },
          { text: 'JavaScript Scripting', link: '/features/scripting' },
          { text: 'Packet Inspector & Diagnostics', link: '/features/packet-inspector' }
        ]
      },
      {
        text: 'Guides',
        items: [
          { text: 'Home Assistant & Zigbee2MQTT', link: '/guides/home-assistant-zigbee2mqtt' },
          { text: 'Monitoring Mosquitto $SYS', link: '/guides/mosquitto-sys-monitoring' },
          { text: 'Deleting Retained Messages', link: '/guides/clean-retained-messages' },
          { text: 'MQTT 5.0 Auth & mTLS', link: '/guides/mqtt5-enhanced-auth-mtls' },
          { text: 'Binary, MessagePack & Sparkplug B', link: '/guides/binary-payload-decoding' }
        ]
      },
      { text: 'Releases', link: 'https://github.com/chkr1011/mqttMultimeter/releases' }
    ],

    sidebar: [
      {
        text: 'Start',
        items: [
          { text: 'Overview', link: '/' },
          { text: 'Getting Started', link: '/getting-started' }
        ]
      },
      {
        text: 'Features',
        items: [
          { text: 'Topic Explorer', link: '/features/topic-explorer' },
          { text: 'Live Payload Charts', link: '/features/payload-charts' },
          { text: 'Payload Diff View', link: '/features/payload-diff' },
          { text: 'Payload Previews & Hex', link: '/features/payload-inspection' },
          { text: 'Broker Dashboard & Traffic Profiler', link: '/features/broker-dashboard' },
          { text: 'Inflight Messages', link: '/features/inflight' },
          { text: 'Connections, TLS & Auth', link: '/features/connections-security' },
          { text: 'Publish & Subscribe', link: '/features/publish-subscribe' },
          { text: 'JavaScript Scripting', link: '/features/scripting' },
          { text: 'Packet Inspector & Diagnostics', link: '/features/packet-inspector' }
        ]
      },
      {
        text: 'Practical Guides',
        items: [
          { text: 'Home Assistant & Zigbee2MQTT', link: '/guides/home-assistant-zigbee2mqtt' },
          { text: 'Monitoring Mosquitto $SYS', link: '/guides/mosquitto-sys-monitoring' },
          { text: 'Deleting Retained Messages', link: '/guides/clean-retained-messages' },
          { text: 'MQTT 5.0 Auth & mTLS', link: '/guides/mqtt5-enhanced-auth-mtls' },
          { text: 'Binary, MessagePack & Sparkplug B', link: '/guides/binary-payload-decoding' }
        ]
      }
    ],

    search: {
      provider: 'local'
    },

    socialLinks: [
      { icon: 'github', link: 'https://github.com/chkr1011/mqttMultimeter' }
    ],

    editLink: {
      pattern: 'https://github.com/chkr1011/mqttMultimeter/edit/main/docs/:path',
      text: 'Edit this page on GitHub'
    },

    footer: {
      message: 'Released under the MIT License.',
      copyright: 'Built with MQTTnet and Avalonia'
    }
  }
})
