using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolMS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218105549_AddStaffAttendanceAndPayroll : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "payroll_settings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                deduct_absences = table.Column<bool>(type: "boolean", nullable: false),
                free_absences_per_month = table.Column<int>(type: "integer", nullable: false),
                lates_per_absence = table.Column<int>(type: "integer", nullable: false),
                deduct_leave = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payroll_settings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "salary_components",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                calc_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_salary_components", x => x.id);
                table.ForeignKey(
                    name: "fk_salary_components_staff_staff_id",
                    column: x => x.staff_id,
                    principalTable: "staff",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "salary_slips",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                slip_no = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                month = table.Column<DateOnly>(type: "date", nullable: false),
                basic_salary = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                payable_basic = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                days_in_month = table.Column<int>(type: "integer", nullable: false),
                days_present = table.Column<int>(type: "integer", nullable: false),
                days_absent = table.Column<int>(type: "integer", nullable: false),
                days_late = table.Column<int>(type: "integer", nullable: false),
                days_leave = table.Column<int>(type: "integer", nullable: false),
                unpaid_days = table.Column<decimal>(type: "numeric(5,2)", precision: 12, scale: 2, nullable: false),
                allowances = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                deductions = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                net_salary = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                finalized_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                finalized_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                paid_on = table.Column<DateOnly>(type: "date", nullable: true),
                payment_method = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                payment_reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                remarks = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_salary_slips", x => x.id);
                table.ForeignKey(
                    name: "fk_salary_slips_staff_staff_id",
                    column: x => x.staff_id,
                    principalTable: "staff",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "staff_attendance",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                staff_id = table.Column<Guid>(type: "uuid", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                remarks = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff_attendance", x => x.id);
                table.ForeignKey(
                    name: "fk_staff_attendance_staff_staff_id",
                    column: x => x.staff_id,
                    principalTable: "staff",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "salary_slip_lines",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                slip_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                is_manual = table.Column<bool>(type: "boolean", nullable: false),
                is_absence_deduction = table.Column<bool>(type: "boolean", nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_salary_slip_lines", x => x.id);
                table.ForeignKey(
                    name: "fk_salary_slip_lines_salary_slips_slip_id",
                    column: x => x.slip_id,
                    principalTable: "salary_slips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_payroll_settings_school_id",
            table: "payroll_settings",
            column: "school_id",
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_salary_components_school_id",
            table: "salary_components",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_salary_components_staff_id",
            table: "salary_components",
            column: "staff_id");

        migrationBuilder.CreateIndex(
            name: "ix_salary_slip_lines_school_id",
            table: "salary_slip_lines",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_salary_slip_lines_slip_id",
            table: "salary_slip_lines",
            column: "slip_id");

        migrationBuilder.CreateIndex(
            name: "ix_salary_slips_school_id",
            table: "salary_slips",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_salary_slips_school_id_slip_no",
            table: "salary_slips",
            columns: new[] { "school_id", "slip_no" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_salary_slips_staff_id_month",
            table: "salary_slips",
            columns: new[] { "staff_id", "month" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_staff_attendance_date",
            table: "staff_attendance",
            column: "date");

        migrationBuilder.CreateIndex(
            name: "ix_staff_attendance_school_id",
            table: "staff_attendance",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_staff_attendance_staff_id_date",
            table: "staff_attendance",
            columns: new[] { "staff_id", "date" },
            unique: true,
            filter: "is_deleted = false");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "payroll_settings");

        migrationBuilder.DropTable(
            name: "salary_components");

        migrationBuilder.DropTable(
            name: "salary_slip_lines");

        migrationBuilder.DropTable(
            name: "staff_attendance");

        migrationBuilder.DropTable(
            name: "salary_slips");
    }
}
