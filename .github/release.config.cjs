module.exports = {
  branches: [process.env.DEFAULT_BRANCH],
  plugins: [
    ['@semantic-release/commit-analyzer', { preset: 'conventionalcommits', presetConfig: {} }],
    ['@semantic-release/release-notes-generator', { preset: 'conventionalcommits', presetConfig: {} }],
    ['@semantic-release/exec', {
      prepareCmd: 'sh .github/scripts/tag-release-images.sh ${nextRelease.version}',
    }],
    ['@semantic-release/github', {
      assets: [
        'release-assets/modem-exporter-linux-amd64',
        'release-assets/modem-exporter-freebsd-amd64',
        'release-assets/modem-exporter-windows-amd64.exe',
      ],
      successComment: false,
      failComment: false,
    }],
  ],
};
