window.placasCart = {
    load: key => window.localStorage.getItem(key),
    save: (key, value) => window.localStorage.setItem(key, value),
    loadCheckout: () => window.sessionStorage.getItem("placas-infinity-checkout-draft-v1"),
    saveCheckout: value => window.sessionStorage.setItem("placas-infinity-checkout-draft-v1", value),
    clearCheckout: () => window.sessionStorage.removeItem("placas-infinity-checkout-draft-v1")
};
