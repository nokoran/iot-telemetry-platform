FROM golang:alpine AS builder
RUN apk add --no-cache git
RUN go install go.k6.io/xk6/cmd/xk6@latest
RUN xk6 build \
    --with github.com/pmalhaire/xk6-mqtt@latest \
    --output /usr/local/bin/k6

FROM alpine:3.20
COPY --from=builder /usr/local/bin/k6 /usr/local/bin/k6
COPY scenarios/ /scenarios/
ENTRYPOINT ["k6"]
