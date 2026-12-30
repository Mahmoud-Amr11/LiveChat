const apiOrigin = window.location.port === '4200'
    ? 'https://localhost:7211'
    : window.location.origin;

export const API_BASE_URL = `${apiOrigin}/api`;
