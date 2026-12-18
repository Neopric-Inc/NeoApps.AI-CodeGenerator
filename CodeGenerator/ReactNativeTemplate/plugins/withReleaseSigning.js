// Signs release builds with the app's own upload key when the build gives one, instead of Expo's debug key (which
// Google Play rejects). The key never sits in the project: Gradle reads it from properties, which the build passes as
// environment variables (ORG_GRADLE_PROJECT_NEOAPPS_UPLOAD_STORE_FILE, ..._STORE_PASSWORD, ..._KEY_ALIAS, ..._KEY_PASSWORD).
const { withAppBuildGradle } = require("expo/config-plugins");

const MARK = "// neoapps: release signing";

module.exports = function withReleaseSigning(config) {
  return withAppBuildGradle(config, (cfg) => {
    let g = cfg.modResults.contents;
    if (g.includes(MARK)) return cfg;
    g = g.replace(/signingConfigs\s*\{/, `signingConfigs {
        ${MARK}
        if (findProperty('NEOAPPS_UPLOAD_STORE_FILE')) {
            release {
                storeFile file(findProperty('NEOAPPS_UPLOAD_STORE_FILE'))
                storePassword findProperty('NEOAPPS_UPLOAD_STORE_PASSWORD')
                keyAlias findProperty('NEOAPPS_UPLOAD_KEY_ALIAS')
                keyPassword findProperty('NEOAPPS_UPLOAD_KEY_PASSWORD')
            }
        }`);
    g = g.replace(/(release\s*\{[^{}]*?)signingConfig signingConfigs\.debug/,
      `$1signingConfig findProperty('NEOAPPS_UPLOAD_STORE_FILE') ? signingConfigs.release : signingConfigs.debug`);
    cfg.modResults.contents = g;
    return cfg;
  });
};
