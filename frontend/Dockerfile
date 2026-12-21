# ==============================================================================
# OpenPulse Frontend — Multi-Stage Production Dockerfile (Node 24 + Nginx Alpine, Non-Root)
# ==============================================================================

FROM node:24-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .

# Empty default makes the SPA use same-origin relative /api/* paths proxied by Nginx.
ARG VITE_API_BASE_URL=""
ENV VITE_API_BASE_URL=$VITE_API_BASE_URL

RUN npm run build

FROM nginx:1.27-alpine AS runtime

COPY nginx.conf /etc/nginx/nginx.conf
COPY --from=build /app/dist /usr/share/nginx/html

# Ensure runtime directories are owned by the unprivileged nginx user.
RUN chown -R nginx:nginx /usr/share/nginx/html /var/cache/nginx /var/log/nginx

EXPOSE 8080

USER nginx

HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=3 \
    CMD wget -qO- http://127.0.0.1:8080/health/live || exit 1

CMD ["nginx", "-g", "daemon off;"]
