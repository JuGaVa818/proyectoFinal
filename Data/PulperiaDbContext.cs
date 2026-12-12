using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiPulperiaDeBarrio.Models;

namespace MiPulperiaDeBarrio.Data;

public sealed class PulperiaDbContext(DbContextOptions<PulperiaDbContext> options)
    : DbContext(options)
{
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<InventarioSucursal> InventarioSucursales => Set<InventarioSucursal>();
    public DbSet<Reserva> Reservas => Set<Reserva>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("user_03");

        modelBuilder.Entity<Sucursal>(entity =>
        {
            entity.ToTable("sucursales");
            entity.HasKey(item => item.SucursalId);
            entity.Property(item => item.SucursalId).HasColumnName("sucursal_id").ValueGeneratedOnAdd();
            entity.Property(item => item.Nombre).HasColumnName("nombre").HasMaxLength(120).IsRequired();
            entity.Property(item => item.Provincia).HasColumnName("provincia").HasMaxLength(80).IsRequired();
            entity.Property(item => item.Canton).HasColumnName("canton").HasMaxLength(80).IsRequired();
            entity.Property(item => item.Distrito).HasColumnName("distrito").HasMaxLength(80).IsRequired();
            entity.Property(item => item.Direccion).HasColumnName("direccion").HasMaxLength(250).IsRequired();
            entity.Property(item => item.Telefono).HasColumnName("telefono").HasMaxLength(30).IsRequired();
            entity.Property(item => item.Correo).HasColumnName("correo").HasMaxLength(254);
            entity.Property(item => item.Activa).HasColumnName("activa").HasDefaultValue(true);
            ConfigureTimestamp(entity.Property(item => item.CreadoEn), "creado_en");
            ConfigureTimestamp(entity.Property(item => item.ActualizadoEn), "actualizado_en");
            entity.HasIndex(item => new { item.Nombre, item.Provincia, item.Canton, item.Distrito })
                .IsUnique().HasDatabaseName("uq_sucursales_nombre_ubicacion");
        });

        modelBuilder.Entity<Cliente>(entity =>
        {
            entity.ToTable("clientes");
            entity.HasKey(item => item.ClienteId);
            entity.Property(item => item.ClienteId).HasColumnName("cliente_id").ValueGeneratedOnAdd();
            entity.Property(item => item.Nombre).HasColumnName("nombre").HasMaxLength(80).IsRequired();
            entity.Property(item => item.Apellidos).HasColumnName("apellidos").HasMaxLength(120).IsRequired();
            entity.Property(item => item.Correo).HasColumnName("correo").HasMaxLength(254).IsRequired();
            entity.Property(item => item.Telefono).HasColumnName("telefono").HasMaxLength(30).IsRequired();
            entity.Property(item => item.Activo).HasColumnName("activo").HasDefaultValue(true);
            ConfigureTimestamp(entity.Property(item => item.CreadoEn), "creado_en");
            ConfigureTimestamp(entity.Property(item => item.ActualizadoEn), "actualizado_en");
            entity.HasIndex(item => item.Correo).IsUnique();
        });

        modelBuilder.Entity<Producto>(entity =>
        {
            entity.ToTable("productos");
            entity.HasKey(item => item.ProductoId);
            entity.Property(item => item.ProductoId).HasColumnName("producto_id").ValueGeneratedOnAdd();
            entity.Property(item => item.Codigo).HasColumnName("codigo").HasMaxLength(40).IsRequired();
            entity.Property(item => item.Nombre).HasColumnName("nombre").HasMaxLength(160).IsRequired();
            entity.Property(item => item.Descripcion).HasColumnName("descripcion").HasMaxLength(500).IsRequired();
            entity.Property(item => item.Categoria).HasColumnName("categoria").HasMaxLength(80).IsRequired();
            entity.Property(item => item.Atributos).HasColumnName("atributos").HasColumnType("jsonb").IsRequired();
            entity.Property(item => item.Precio).HasColumnName("precio").HasPrecision(12, 2);
            entity.Property(item => item.MaxReservaUnidades).HasColumnName("max_reserva_unidades");
            entity.Property(item => item.MaxReservaHoras).HasColumnName("max_reserva_horas");
            entity.Property(item => item.ExistenciaMinima).HasColumnName("existencia_minima");
            entity.Property(item => item.Activo).HasColumnName("activo").HasDefaultValue(true);
            ConfigureTimestamp(entity.Property(item => item.CreadoEn), "creado_en");
            ConfigureTimestamp(entity.Property(item => item.ActualizadoEn), "actualizado_en");
            entity.HasIndex(item => item.Codigo).IsUnique();
        });

        modelBuilder.Entity<InventarioSucursal>(entity =>
        {
            entity.ToTable("inventario_sucursal");
            entity.HasKey(item => new { item.SucursalId, item.ProductoId });
            entity.Property(item => item.SucursalId).HasColumnName("sucursal_id");
            entity.Property(item => item.ProductoId).HasColumnName("producto_id");
            entity.Property(item => item.CantidadDisponible).HasColumnName("cantidad_disponible");
            entity.Property(item => item.CantidadReservada).HasColumnName("cantidad_reservada");
            ConfigureTimestamp(entity.Property(item => item.ActualizadoEn), "actualizado_en");
            entity.HasOne(item => item.Sucursal).WithMany().HasForeignKey(item => item.SucursalId);
            entity.HasOne(item => item.Producto).WithMany().HasForeignKey(item => item.ProductoId);
        });

        modelBuilder.Entity<Reserva>(entity =>
        {
            entity.ToTable("reservas");
            entity.HasKey(item => item.ReservaId);
            entity.Property(item => item.ReservaId).HasColumnName("reserva_id").ValueGeneratedOnAdd();
            entity.Property(item => item.Codigo).HasColumnName("codigo").HasMaxLength(60).IsRequired();
            entity.Property(item => item.ClienteId).HasColumnName("cliente_id");
            entity.Property(item => item.SucursalId).HasColumnName("sucursal_id");
            entity.Property(item => item.ProductoId).HasColumnName("producto_id");
            entity.Property(item => item.Cantidad).HasColumnName("cantidad");
            entity.Property(item => item.PrecioUnitario).HasColumnName("precio_unitario").HasPrecision(12, 2).ValueGeneratedOnAdd();
            entity.Property(item => item.Estado).HasColumnName("estado").HasMaxLength(12);
            entity.Property(item => item.CreadoEn).HasColumnName("creado_en").HasColumnType("timestamp with time zone").ValueGeneratedOnAdd();
            entity.Property(item => item.VenceEn).HasColumnName("vence_en").HasColumnType("timestamp with time zone").ValueGeneratedOnAdd();
            entity.Property(item => item.FinalizadoEn).HasColumnName("finalizado_en").HasColumnType("timestamp with time zone");
            entity.HasOne(item => item.Cliente).WithMany().HasForeignKey(item => item.ClienteId);
            entity.HasOne(item => item.Sucursal).WithMany().HasForeignKey(item => item.SucursalId);
            entity.HasOne(item => item.Producto).WithMany().HasForeignKey(item => item.ProductoId);
        });
    }

    private static void ConfigureTimestamp(PropertyBuilder<DateTimeOffset> property, string columnName) =>
        property.HasColumnName(columnName)
            .HasColumnType("timestamp with time zone")
            .HasDefaultValueSql("now()")
            .ValueGeneratedOnAddOrUpdate();
}

