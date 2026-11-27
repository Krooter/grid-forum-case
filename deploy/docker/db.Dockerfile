# One image per service database (spec/references/00-architecture.md §4): PostgreSQL with that
# service's database name and user. It holds no tables: the service applies its own EF Core
# migrations when it starts (D-20). The password comes from the environment, never from the image.
FROM postgres:17-alpine
ARG DB_NAME
ENV POSTGRES_DB=${DB_NAME} \
    POSTGRES_USER=${DB_NAME}
HEALTHCHECK --interval=3s --timeout=3s --retries=20 CMD pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB"
