# syntax=docker/dockerfile:1

FROM node:24-alpine AS build
WORKDIR /app

# Слой с зависимостями кэшируется отдельно от исходников.
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

FROM nginx:alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80

HEALTHCHECK --interval=15s --timeout=3s --retries=5 --start-period=5s \
    CMD wget -q -O /dev/null http://127.0.0.1/healthz || exit 1
