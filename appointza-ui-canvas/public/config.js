// This file is served to every visitor. Keep credentials and payment secrets out of it.
window.APP_CONFIG = {
  // URLs/port are NOT set here. Edit appointza-urls.json (next to appointza.exe in the build).
  baseurl: "",
  uiBaseUrl: "",
  marketingDomain: "appointza.com",
  domainname: "appointza.com",

  production: true,
  debugMode: false,

  googleMapsApiKey: "AIzaSyCpgFKWRzhotWFPW5smIfAAXxPGGHQMsHQ",
  vapidKey: "BG6qfOt_h6ujiW_J14D57NDN_B-O2MS5WN-lq6C-d6ZpjJLYUnkBslIonPEnd55Ds-29ph9kU1IZisxaW-IMDBo",

  razorpayKeyId: "rzp_live_RCRKKPVDZ3tLDv",
  razorpayTestMode: false,

  appTitle: "Appointza",
  version: "1.0.0",

  features: {
    enableDebugLogs: false,
    enableAnalytics: false,
    enableErrorReporting: false,
  },
};
