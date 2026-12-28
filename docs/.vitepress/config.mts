import { defineConfig } from 'vitepress'

export default defineConfig({
  title: 'mqttMultimeter',
  description: 'Cross-platform diagnostic tool for MQTT brokers, topics, payloads, and scripting.',
  base: '/mqttMultimeter/',
  cleanUrls: true,
  lastUpdated: true,
  srcExclude: [
    'channel-handling.md',
    'high-throughput-guide.md',
    'mosquitto-unsuback-dropped-issue.md'
  ],

  head: [
    ['link', { rel: 'icon', type: 'image/png', href: '/mqttMultimeter/favicon.png' }]
  ],

  themeConfig: {
    logo: '/logo.png',
    siteTitle: 'mqttMultimeter',

    nav: [
      { text: 'Getting Started', link: '/getting-started' },
      {
        text: 'Features',
        items: [
          { text: 'Topic Explorer', link: '/features/topic-explorer' },
          { text: 'Payload Previews & Hex', link: '/features/payload-inspection' },
          { text: 'Broker Dashboard & Charts', link: '/features/broker-dashboard' },
          { text: 'Inflight Messages', link: '/features/inflight' },
          { text: 'Connections, TLS & Auth', link: '/features/connections-security' },
          { text: 'Publish & Subscribe', link: '/features/publish-subscribe' },
          { text: 'JavaScript Scripting', link: '/features/scripting' },
          { text: 'Packet Inspector & Diagnostics', link: '/features/packet-inspector' }
        ]
      },
      { text: 'Releases', link: 'https://github.com/chkr1011/mqttMultimeter/releases' }
    ],

    sidebar: [
      {
        text: 'Guide',
        items: [
          { text: 'Overview', link: '/' },
          { text: 'Getting Started', link: '/getting-started' }
        ]
      },
      {
        text: 'Features',
        items: [
          { text: 'Topic Explorer', link: '/features/topic-explorer' },
          { text: 'Payload Previews & Hex', link: '/features/payload-inspection' },
          { text: 'Broker Dashboard & Charts', link: '/features/broker-dashboard' },
          { text: 'Inflight Messages', link: '/features/inflight' },
          { text: 'Connections, TLS & Auth', link: '/features/connections-security' },
          { text: 'Publish & Subscribe', link: '/features/publish-subscribe' },
          { text: 'JavaScript Scripting', link: '/features/scripting' },
          { text: 'Packet Inspector & Diagnostics', link: '/features/packet-inspector' }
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
